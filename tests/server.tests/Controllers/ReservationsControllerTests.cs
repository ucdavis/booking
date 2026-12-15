using System.Security.Claims;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Server.Controllers;
using Server.Core.Data;
using Server.Core.Domain;
using Server.Models.Reservations;
using Server.Services;

namespace Server.Tests.Controllers;

public class ReservationsControllerTests
{
    [Fact]
    public async Task Upcoming_returns_all_future_pending_and_approved_occurrences_in_start_order()
    {
        using var db = TestDbContextFactory.CreateInMemory();
        var series = CreateSeries("requester");
        var now = DateTimeOffset.UtcNow;
        // More than a typical page proves the list is not silently truncated.
        var future = Enumerable.Range(1, 35).Reverse()
            .Select(day => AddReservation(db, series, now.AddDays(day), day % 2 == 0 ? "approved" : "pending"))
            .ToList();
        AddReservation(db, series, now.AddMinutes(-10), "approved");
        AddReservation(db, series, now.AddDays(-1), "pending");
        AddReservation(db, series, now.AddHours(1), "canceled");
        AddReservation(db, series, now.AddHours(2), "rejected");
        AddReservation(db, CreateSeries("someone-else"), now.AddHours(1), "approved");
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var result = await CreateController(db, "requester").GetUpcoming();

        var rows = Rows(result);
        rows.Select(row => row.Id).Should().Equal(future.OrderBy(item => item.StartsAt).Select(item => item.Id));
        var limited = Rows(await CreateController(db, "requester").GetUpcoming(limit: 3));
        limited.Select(row => row.Id).Should().Equal(rows.Take(3).Select(row => row.Id));
        var first = rows[0];
        first.ResourceId.Should().Be(series.ResourceId);
        first.ResourceName.Should().Be("Room 1155");
        first.ResourceKind.Should().Be("room");
        first.Building.Should().Be("Resnick Center");
        first.Purpose.Should().Be("Project planning meeting");
        first.Start.Should().Be(now.AddDays(1));
        first.End.Should().Be(now.AddDays(1).AddHours(1));
        first.Status.Should().Be("pending");
        db.ChangeTracker.Entries().Should().BeEmpty();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task Upcoming_rejects_nonpositive_limits(int limit)
    {
        using var db = TestDbContextFactory.CreateInMemory();
        (await CreateController(db, "requester").GetUpcoming(limit: limit)).Result.Should().BeOfType<BadRequestObjectResult>();
    }

    [Fact]
    public async Task Upcoming_uses_effective_requester_not_creator_or_emulation_actor()
    {
        using var db = TestDbContextFactory.CreateInMemory();
        var series = CreateSeries("target");
        series.CreatedByUser = new User { IamId = "actor", Name = "Actor" };
        series.Title = null;
        var expected = AddReservation(db, series, DateTimeOffset.UtcNow.AddDays(1), "approved");
        AddReservation(db, CreateSeries("actor"), DateTimeOffset.UtcNow.AddDays(2), "approved");
        await db.SaveChangesAsync();
        var controller = CreateController(db, "target");
        controller.HttpContext.Items[EmulationService.ActorItemKey] = new ClaimsPrincipal(
            new ClaimsIdentity([new Claim("ucdPersonIAMID", "actor")], "TestAuth"));

        var rows = Rows(await controller.GetUpcoming());

        rows.Should().ContainSingle().Which.Id.Should().Be(expected.Id);
        rows[0].Purpose.Should().BeNull();
    }

    [Theory]
    [InlineData("unknown")]
    [InlineData("inactive")]
    public async Task Upcoming_returns_empty_for_users_without_accessible_reservations(string iamId)
    {
        using var db = TestDbContextFactory.CreateInMemory();
        var series = CreateSeries("inactive");
        series.RequesterUser.IsActive = false;
        AddReservation(db, series, DateTimeOffset.UtcNow.AddDays(1), "approved");
        await db.SaveChangesAsync();

        Rows(await CreateController(db, iamId).GetUpcoming()).Should().BeEmpty();
    }

    [Fact]
    public async Task Upcoming_forbids_missing_iam_identity()
    {
        using var db = TestDbContextFactory.CreateInMemory();

        var result = await CreateController(db, null).GetUpcoming();

        result.Result.Should().BeOfType<ForbidResult>();
    }

    [Theory]
    [InlineData("pending")]
    [InlineData("approved")]
    public async Task Cancel_updates_only_selected_occurrence_and_appends_one_event_on_repeated_requests(string status)
    {
        using var db = TestDbContextFactory.CreateInMemory();
        var series = CreateSeries("requester");
        var reservation = AddReservation(db, series, DateTimeOffset.UtcNow.AddDays(1), status);
        var sibling = AddReservation(db, series, DateTimeOffset.UtcNow.AddDays(2), status);
        db.ReservationEvents.Add(new ReservationEvent
        {
            Reservation = reservation, ReservationRevision = 1, EventType = "created",
            ActorUser = series.RequesterUser, ActorName = "requester", DetailsJson = "{}",
        });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var controller = CreateController(db, "requester");

        (await controller.Cancel(reservation.Id)).Should().BeOfType<NoContentResult>();
        (await controller.Cancel(reservation.Id)).Should().BeOfType<NoContentResult>();
        db.ChangeTracker.Clear();

        var saved = await db.Reservations.FindAsync(reservation.Id);
        saved!.Status.Should().Be("canceled");
        saved.Revision.Should().Be(2);
        saved.UpdatedAt.Should().BeAfter(DateTimeOffset.UtcNow.AddMinutes(-1));
        (await db.Reservations.FindAsync(sibling.Id))!.Status.Should().Be(status);
        var events = db.ReservationEvents.OrderBy(item => item.ReservationRevision).ToList();
        events.Should().HaveCount(2);
        events[0].EventType.Should().Be("created");
        events[1].EventType.Should().Be("canceled");
        events[1].ReservationRevision.Should().Be(2);
        events[1].ActorUserId.Should().Be(series.RequesterUserId);
        events[1].ActorName.Should().Be("requester");
        events[1].OccurredAt.Should().Be(saved.UpdatedAt);
        using var details = System.Text.Json.JsonDocument.Parse(events[1].DetailsJson);
        details.RootElement.GetProperty("previousStatus").GetString().Should().Be(status);
        Rows(await controller.GetUpcoming()).Should().ContainSingle().Which.Id.Should().Be(sibling.Id);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("other-user", true)]
    [InlineData("requester", false)]
    public async Task Cancel_rejects_missing_identity_other_users_and_inactive_users(string? iamId, bool isActive)
    {
        using var db = TestDbContextFactory.CreateInMemory();
        var series = CreateSeries("requester");
        series.RequesterUser.IsActive = isActive;
        var reservation = AddReservation(db, series, DateTimeOffset.UtcNow.AddDays(1), "approved");
        await db.SaveChangesAsync();

        var result = await CreateController(db, iamId).Cancel(reservation.Id);

        if (iamId == null)
        {
            result.Should().BeOfType<ForbidResult>();
        }
        else
        {
            result.Should().BeOfType<NotFoundObjectResult>();
        }
        reservation.Status.Should().Be("approved");
        db.ReservationEvents.Should().BeEmpty();
    }

    [Theory]
    [InlineData("pending", -1)]
    [InlineData("approved", -1)]
    [InlineData("rejected", 1)]
    public async Task Cancel_rejects_started_or_rejected_reservations(string status, int minutes)
    {
        using var db = TestDbContextFactory.CreateInMemory();
        var reservation = AddReservation(db, CreateSeries("requester"), DateTimeOffset.UtcNow.AddMinutes(minutes), status);
        await db.SaveChangesAsync();

        (await CreateController(db, "requester").Cancel(reservation.Id)).Should().BeOfType<ConflictObjectResult>();

        reservation.Status.Should().Be(status);
        reservation.Revision.Should().Be(1);
        db.ReservationEvents.Should().BeEmpty();
    }

    [Fact]
    public async Task Cancel_records_real_actor_when_emulating_requester()
    {
        using var db = TestDbContextFactory.CreateInMemory();
        var reservation = AddReservation(db, CreateSeries("target"), DateTimeOffset.UtcNow.AddDays(1), "approved");
        var actor = new User { IamId = "actor", Name = "Admin Actor" };
        db.Users.Add(actor);
        await db.SaveChangesAsync();
        var controller = CreateController(db, "target");
        controller.HttpContext.Items[EmulationService.ActorItemKey] = new ClaimsPrincipal(
            new ClaimsIdentity([new Claim("ucdPersonIAMID", "actor")], "TestAuth"));

        (await controller.Cancel(reservation.Id)).Should().BeOfType<NoContentResult>();

        var audit = db.ReservationEvents.Single();
        audit.ActorUserId.Should().Be(actor.Id);
        audit.ActorName.Should().Be("Admin Actor");
        using var details = System.Text.Json.JsonDocument.Parse(audit.DetailsJson);
        details.RootElement.GetProperty("requesterIamId").GetString().Should().Be("target");
    }

    private static List<UpcomingReservationResponse> Rows(ActionResult<List<UpcomingReservationResponse>> result)
        => result.Result.Should().BeOfType<OkObjectResult>().Subject.Value.Should()
            .BeOfType<List<UpcomingReservationResponse>>().Subject;

    private static ReservationsController CreateController(AppDbContext db, string? iamId)
    {
        var claims = new List<Claim>();
        if (iamId != null)
        {
            claims.Add(new Claim("ucdPersonIAMID", iamId));
        }
        return new ReservationsController(db)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(claims, "TestAuth")),
                },
            },
        };
    }

    private static Reservation AddReservation(AppDbContext db, ReservationSeries series, DateTimeOffset start, string status)
    {
        var reservation = new Reservation
        {
            ReservationSeries = series,
            OccurrenceNumber = db.Reservations.Local.Count + 1,
            StartsAt = start,
            EndsAt = start.AddHours(1),
            Status = status,
        };
        db.Reservations.Add(reservation);
        return reservation;
    }

    private static ReservationSeries CreateSeries(string iamId)
    {
        var user = new User { IamId = iamId, Name = iamId };
        var resource = new Resource
        {
            Name = "Room 1155", NameKey = "ROOM 1155", Slug = "room-1155", Category = "room",
            Team = new Team { Name = "Team", Slug = "team" },
            Space = new Space { Name = "Resnick Center", Slug = "resnick", TimeZoneId = "America/Los_Angeles" },
            UpdatedByUser = user,
        };
        return new ReservationSeries
        {
            Resource = resource,
            RequesterUser = user,
            CreatedByUser = user,
            ResourceConfig = new ResourceConfig
            {
                Resource = resource, FormJson = "{}", DetailsJson = "{}", CreatedByUser = user,
            },
            Title = "Project planning meeting", FormResponsesJson = "{}", TimeZoneId = "America/Los_Angeles",
        };
    }
}
