using System.Reflection;
using System.Security.Claims;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Server.Controllers;
using Server.Core.Data;
using Server.Core.Domain;
using Server.Core.Resources;
using Server.Models.Catalog;
using Server.Services;

namespace Server.Tests.Controllers;

public class CatalogControllerTests
{
    [Theory]
    [InlineData("availability", false)]
    [InlineData("details", true)]
    public async Task Public_catalog_inherits_root_policy_and_limits_detail_fields(string publicAccess, bool showDetails)
    {
        using var db = TestDbContextFactory.CreateInMemory();
        await Seed(db);
        foreach (var resource in await db.Resources.Where(resource => resource.ParentResourceId == null).ToListAsync())
            resource.PublicAccess = publicAccess;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var response = ReadOk(await Controller(db).GetCatalog());

        response.Resources.Should().HaveCount(4);
        foreach (var resource in response.Resources)
        {
            resource.Name.Should().NotBeNullOrWhiteSpace();
            resource.Building.Should().NotBeNullOrWhiteSpace();
            resource.TimeZoneId.Should().Be("America/Los_Angeles");
            resource.OpeningHours!["monday"].Should().ContainSingle();
            if (showDetails)
            {
                resource.Description.Should().NotBeNullOrWhiteSpace();
                resource.Floor.Should().NotBeNullOrWhiteSpace();
                resource.Features.Should().NotBeEmpty();
            }
            else
            {
                resource.Description.Should().BeNull();
                resource.Capacity.Should().BeNull();
                resource.Floor.Should().BeNull();
                resource.Features.Should().BeEmpty();
            }
            ReadOk(await Controller(db).GetResource(resource.Id)).Should().BeEquivalentTo(resource);
        }
        if (showDetails) response.Buildings.Should().OnlyContain(building => building.Address != null);
        else response.Buildings.Should().OnlyContain(building => building.Address == null);
        response.Resources.Single(resource => resource.Name == "Bench A3").ParentResourceId.Should().NotBeNull();
    }

    [Fact]
    public async Task Catalog_reads_the_latest_published_config_when_history_and_a_newer_draft_exist()
    {
        using var db = TestDbContextFactory.CreateInMemory();
        await Seed(db);
        var room = await db.Resources.SingleAsync(resource => resource.Slug == "resnick-1155");
        var original = await db.ResourceConfigs.SingleAsync(config => config.ResourceId == room.Id);
        foreach (var version in new[] { 2, 3, 4 })
        {
            db.ResourceConfigs.Add(new ResourceConfig
            {
                ResourceId = room.Id, Version = version, FormSchemaVersion = 1, FormJson = "{}",
                DetailsJson = JsonSerializer.Serialize(new { catalog = new { floor = $"Floor {version}" } }),
                CreatedByUserId = original.CreatedByUserId,
                PublishedByUserId = version == 4 ? null : original.PublishedByUserId,
                PublishedAt = version == 4 ? null : DateTimeOffset.UtcNow,
            });
        }
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        ReadOk(await Controller(db).GetResource(room.Id)).Floor.Should().Be("Floor 3");
        (await db.ResourceConfigs.CountAsync(config => config.ResourceId == room.Id)).Should().Be(4);
    }

    [Fact]
    public async Task Catalog_uses_published_metadata_and_does_not_expose_private_config_or_reservations()
    {
        using var db = TestDbContextFactory.CreateInMemory();
        await Seed(db);
        var room = await db.Resources.SingleAsync(resource => resource.Slug == "resnick-1155");
        var published = await db.ResourceConfigs.SingleAsync(config => config.ResourceId == room.Id);
        var originalFloor = ResourceDisplayMetadata.Read(1, published.DetailsJson).Floor;
        db.ResourceConfigs.Add(new ResourceConfig
        {
            ResourceId = room.Id, Version = 2, FormSchemaVersion = 1, FormJson = "{}",
            DetailsJson = """{"catalog":{"floor":"Unpublished secret"},"billingRates":[{"account":"secret"}]}""",
            CreatedByUserId = published.CreatedByUserId,
        });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var response = ReadOk(await Controller(db).GetCatalog());

        response.Resources.Should().HaveCount(4);
        response.Buildings.Should().HaveCount(2);
        response.Buildings.Sum(building => building.ResourceCount).Should().Be(4);
        var result = response.Resources.Single(resource => resource.Id == room.Id);
        result.Floor.Should().Be(originalFloor);
        result.Features.Should().Contain("Video conferencing");
        result.OpeningHours!["monday"].Single().End.Should().Be("18:00");
        var lab = response.Resources.Single(resource => resource.Name == "Teaching Lab 2215");
        lab.ChildResourceCount.Should().Be(1);
        lab.ReservationMode.Should().Be("child-resources");
        response.Resources.Single(resource => resource.Name == "Bench A3").ParentResourceId.Should().Be(lab.Id);
        var json = JsonSerializer.Serialize(response);
        foreach (var secret in new[] { "Unpublished secret", "secret", "FormJson", "DetailsJson", "Payments", "Project planning meeting", "sample@example.test" })
            json.Should().NotContain(secret);
        db.ChangeTracker.Entries().Should().BeEmpty();
        (await Controller(db).GetResource(int.MaxValue)).Result.Should().BeOfType<NotFoundResult>();
    }

    [Theory]
    [InlineData("private")]
    [InlineData("inactive-parent")]
    [InlineData("inactive-space")]
    [InlineData("unpublished-parent")]
    [InlineData("cycle")]
    public async Task Catalog_hides_inaccessible_ancestors_and_their_children(string reason)
    {
        using var db = TestDbContextFactory.CreateInMemory();
        await Seed(db);
        var lab = await db.Resources.SingleAsync(resource => resource.Slug == "resnick-lab-2215");
        var bench = await db.Resources.SingleAsync(resource => resource.Slug == "resnick-bench-a3");
        if (reason == "private") lab.PublicAccess = "none";
        if (reason == "inactive-parent") lab.IsActive = false;
        if (reason == "inactive-space") (await db.Spaces.FindAsync(lab.SpaceId))!.IsActive = false;
        if (reason == "unpublished-parent")
        {
            var config = await db.ResourceConfigs.SingleAsync(config => config.ResourceId == lab.Id);
            config.PublishedAt = null;
            config.PublishedByUserId = null;
        }
        if (reason == "cycle") lab.ParentResourceId = bench.Id;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var result = ReadOk(await Controller(db).GetCatalog());
        result.Resources.Should().NotContain(resource => resource.Id == lab.Id || resource.Id == bench.Id);
        (await Controller(db).GetResource(lab.Id)).Result.Should().BeOfType<NotFoundResult>();
        (await Controller(db).GetResource(bench.Id)).Result.Should().BeOfType<NotFoundResult>();
        if (reason == "inactive-space") result.Buildings.Should().NotContain(building => building.Id == lab.SpaceId);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("{\"catalog\":{\"features\":[1]},\"openingHours\":false}")]
    [InlineData("{\"openingHours\":{\"monday\":[{\"start\":\"bad\",\"end\":\"18:00\"}]}}")]
    public async Task Unsupported_display_settings_do_not_crash_catalog_or_leak_documents(string settings)
    {
        using var db = TestDbContextFactory.CreateInMemory();
        await Seed(db);
        foreach (var config in await db.ResourceConfigs.ToListAsync()) config.DetailsJson = settings;
        await db.SaveChangesAsync();
        var result = ReadOk(await Controller(db).GetCatalog());
        result.Resources.Should().HaveCount(4);
        result.Resources.Should().OnlyContain(resource => resource.Features.Length == 0 && resource.OpeningHours == null);
    }

    [Fact]
    public async Task My_reservations_are_scoped_to_the_effective_active_user_even_for_private_or_archived_resources()
    {
        using var db = TestDbContextFactory.CreateInMemory();
        await Seed(db);
        var room = await db.Resources.SingleAsync(resource => resource.Slug == "resnick-1155");
        room.PublicAccess = "none";
        room.IsActive = false;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var mine = ReadOk(await Reservations(db, "sandbox-10001").Mine());
        mine.Should().HaveCount(3);
        mine.Select(reservation => reservation.Start).Should().BeInAscendingOrder();
        mine.Single(reservation => reservation.ResourceId == room.Id).CanViewResource.Should().BeFalse();
        ReadOk(await Reservations(db, "sandbox-10002").Mine()).Should().BeEmpty();
        (await Reservations(db, null).Mine()).Result.Should().BeOfType<UnauthorizedResult>();
        (await Reservations(db, "nonexistent").Mine()).Result.Should().BeOfType<ForbidResult>();
        var requester = await db.Users.SingleAsync(user => user.IamId == "sandbox-10001");
        requester.IsActive = false;
        await db.SaveChangesAsync();
        (await Reservations(db, requester.IamId).Mine()).Result.Should().BeOfType<ForbidResult>();
    }

    [Fact]
    public async Task Legacy_seed_metadata_is_published_as_a_new_version_without_changing_reservation_snapshots()
    {
        using var db = TestDbContextFactory.CreateInMemory();
        await Seed(db);
        var seedType = typeof(AppDbContext).Assembly.GetType("Server.Core.Data.BookingSeedData")!;
        var legacyDetails = (string)seedType.GetField("DetailsJson", BindingFlags.NonPublic | BindingFlags.Static)!.GetRawConstantValue()!;
        foreach (var config in await db.ResourceConfigs.ToListAsync()) config.DetailsJson = legacyDetails;
        await db.SaveChangesAsync();
        var originalConfigIds = await db.ReservationSeries.Select(series => series.ResourceConfigId).ToListAsync();
        db.ChangeTracker.Clear();

        await Seed(db);
        db.ChangeTracker.Clear();

        (await db.ResourceConfigs.CountAsync()).Should().Be(8);
        (await db.ReservationSeries.Select(series => series.ResourceConfigId).ToListAsync()).Should().BeEquivalentTo(originalConfigIds);
        (await db.ResourceConfigs.Where(config => config.Version == 1).Select(config => config.DetailsJson).ToListAsync())
            .Should().OnlyContain(details => details == legacyDetails);
        ReadOk(await Controller(db).GetCatalog()).Resources.Should().OnlyContain(resource => resource.Features.Length > 0);
        await Seed(db);
        (await db.ResourceConfigs.CountAsync()).Should().Be(8);
    }

    private static CatalogController Controller(AppDbContext db) => new(new ResourceCatalogService(db));
    private static ReservationsController Reservations(AppDbContext db, string? iamId)
    {
        var claims = iamId == null ? Array.Empty<Claim>() : new[] { new Claim("ucdPersonIAMID", iamId) };
        return new(db, new ResourceCatalogService(db))
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, iamId == null ? null : "test")) },
            },
        };
    }
    private static T ReadOk<T>(ActionResult<T> result) => (T)result.Result.Should().BeOfType<OkObjectResult>().Subject.Value!;
    private static async Task Seed(AppDbContext db)
    {
        var initializer = new DbInitializer(db, NullLogger<DbInitializer>.Instance, new TestEnvironment());
        var method = typeof(DbInitializer).GetMethod("SeedDevelopmentAsync", BindingFlags.Instance | BindingFlags.NonPublic)!;
        await (Task)method.Invoke(initializer, new object[] { true, CancellationToken.None })!;
        db.ChangeTracker.Clear();
    }
    private sealed class TestEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Test";
        public string ApplicationName { get; set; } = "Server.Tests";
        public string ContentRootPath { get; set; } = "";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
