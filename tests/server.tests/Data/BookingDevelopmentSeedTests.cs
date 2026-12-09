using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Server.Core.Data;
using Server.Core.Domain;

namespace Server.Tests.Data;

public class BookingDevelopmentSeedTests
{
    [Fact]
    public async Task Creates_booking_catalog_and_connected_reservations_without_external_services()
    {
        using var db = TestDbContextFactory.CreateInMemory();

        await BookingDevelopmentSeed.SeedAsync(db);
        db.ChangeTracker.Clear();

        (await db.Spaces.CountAsync()).Should().Be(3);
        (await db.Spaces.Select(space => space.Slug).ToListAsync()).Should()
            .BeEquivalentTo("demo-resnick", "demo-rmi", "hunt-hall");
        (await db.Resources.CountAsync()).Should().Be(12);
        (await db.ResourceConfigs.CountAsync()).Should().Be(12);
        (await db.TeamSpaces.CountAsync()).Should().Be(3);
        var user = await db.Users.SingleAsync();
        user.IamId.Should().Be("sandbox-10002");
        user.Kerberos.Should().Be("basic");
        user.IsAdmin.Should().BeFalse();
        (await db.TeamPermissions.SingleAsync()).Role.Should().Be(TeamRole.Admin);

        var lab = await db.Resources.SingleAsync(resource => resource.Slug == "resnick-lab-2215");
        lab.IsReservable.Should().BeFalse();
        var benches = await db.Resources.Where(resource => resource.ParentResourceId == lab.Id).ToListAsync();
        benches.Should().HaveCount(2);
        benches.Should().OnlyContain(bench => bench.TeamId == lab.TeamId && bench.SpaceId == lab.SpaceId &&
            bench.PublicAccess == null && bench.ApprovalMode == "manual");

        var configs = await db.ResourceConfigs.ToListAsync();
        configs.Should().OnlyContain(config => config.PublishedAt != null && config.PublishedByUserId == user.Id);
        var microscope = await db.Resources.SingleAsync(resource => resource.Slug == "hunt-microscope-02");
        using var details = JsonDocument.Parse(configs.Single(config => config.ResourceId == microscope.Id).DetailsJson);
        details.RootElement.GetProperty("trainingRequired").GetBoolean().Should().BeTrue();

        var reservations = await db.Reservations.Include(reservation => reservation.ReservationSeries)
            .ThenInclude(series => series.ResourceConfig).OrderBy(reservation => reservation.StartsAt).ToListAsync();
        reservations.Select(reservation => reservation.Status).Should().Equal("approved", "pending", "approved");
        reservations.Should().OnlyContain(reservation => reservation.EndsAt > reservation.StartsAt &&
            reservation.ReservationSeries.RequesterUserId == user.Id &&
            reservation.ReservationSeries.ResourceConfig.ResourceId == reservation.ReservationSeries.ResourceId &&
            reservation.ReservationSeries.TimeZoneId == "America/Los_Angeles" &&
            reservation.BillingStatus == "waiting" && reservation.PaymentsInvoiceId == null);
        reservations.Should().OnlyContain(reservation => reservation.StartsAt.Year == 2027 && reservation.EndsAt.Year == 2027);
        reservations[0].StartsAt.Should().Be(new DateTimeOffset(2027, 9, 29, 10, 0, 0, TimeSpan.FromHours(-7)));
    }

    [Fact]
    public async Task Repeated_seed_preserves_edits_and_does_not_duplicate_records()
    {
        using var db = TestDbContextFactory.CreateInMemory();
        await BookingDevelopmentSeed.SeedAsync(db);
        var resource = await db.Resources.SingleAsync(resource => resource.Slug == "resnick-1155");
        resource.Name = "Renamed meeting room";
        resource.NameKey = "RENAMED MEETING ROOM";
        resource.IsActive = false;
        var config = await db.ResourceConfigs.SingleAsync(config => config.ResourceId == resource.Id);
        config.DetailsJson = """{"schemaVersion":1,"billingRates":[]}""";
        var space = await db.Spaces.SingleAsync(space => space.Slug == "hunt-hall");
        space.Address = "Updated address";
        var reservation = await db.Reservations.OrderBy(reservation => reservation.StartsAt).FirstAsync();
        reservation.Status = "canceled";
        var user = await db.Users.SingleAsync();
        user.Name = "Existing name";
        user.Kerberos = null;
        user.IsActive = false;
        var permission = await db.TeamPermissions.SingleAsync();
        db.TeamPermissions.Remove(permission);
        await db.SaveChangesAsync();
        db.TeamPermissions.Add(new TeamPermission { TeamId = permission.TeamId, UserId = permission.UserId, Role = TeamRole.Viewer });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        await BookingDevelopmentSeed.SeedAsync(db);
        db.ChangeTracker.Clear();

        (await db.Users.CountAsync()).Should().Be(1);
        (await db.Teams.CountAsync()).Should().Be(1);
        (await db.Spaces.CountAsync()).Should().Be(3);
        (await db.TeamSpaces.CountAsync()).Should().Be(3);
        (await db.Resources.CountAsync()).Should().Be(12);
        (await db.ResourceConfigs.CountAsync()).Should().Be(12);
        (await db.ReservationSeries.CountAsync()).Should().Be(3);
        (await db.Reservations.CountAsync()).Should().Be(3);
        var saved = await db.Resources.SingleAsync(resource => resource.Slug == "resnick-1155");
        saved.Name.Should().Be("Renamed meeting room");
        saved.IsActive.Should().BeFalse();
        (await db.ResourceConfigs.SingleAsync(config => config.ResourceId == saved.Id)).DetailsJson.Should().Be(config.DetailsJson);
        (await db.Spaces.SingleAsync(space => space.Slug == "hunt-hall")).Address.Should().Be("Updated address");
        (await db.Users.SingleAsync()).Name.Should().Be("Existing name");
        (await db.Users.SingleAsync()).Kerberos.Should().Be("basic");
        (await db.Users.SingleAsync()).IsActive.Should().BeFalse();
        (await db.TeamPermissions.SingleAsync()).Role.Should().Be(TeamRole.Viewer);
        (await db.Reservations.OrderBy(reservation => reservation.StartsAt).FirstAsync()).Status.Should().Be("canceled");
    }

    [Fact]
    public async Task Adds_missing_catalog_records_even_when_other_data_already_exists()
    {
        using var db = TestDbContextFactory.CreateInMemory();
        db.Spaces.Add(new Space
        {
            Slug = "existing-space", Name = "Existing space", TimeZoneId = "America/Los_Angeles",
        });
        await db.SaveChangesAsync();
        await BookingDevelopmentSeed.SeedAsync(db);

        var room = await db.Resources.SingleAsync(resource => resource.Slug == "resnick-3110");
        db.ResourceConfigs.RemoveRange(db.ResourceConfigs.Where(config => config.ResourceId == room.Id));
        db.Resources.Remove(room);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        await BookingDevelopmentSeed.SeedAsync(db);

        (await db.Spaces.CountAsync()).Should().Be(4);
        (await db.Resources.CountAsync()).Should().Be(12);
        (await db.ResourceConfigs.CountAsync()).Should().Be(12);
        (await db.Reservations.CountAsync()).Should().Be(3);
    }
}
