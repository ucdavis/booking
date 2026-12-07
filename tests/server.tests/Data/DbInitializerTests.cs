using System.Reflection;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Server.Core.Data;
using Server.Core.Domain;
using Server.Core.Forms;
using System.Text.Json;

namespace Server.Tests.Data;

public class DbInitializerTests
{
    [Theory]
    [InlineData("Development", true, true)]
    [InlineData("Test", true, true)]
    [InlineData("Development", false, false)]
    [InlineData("Test", false, false)]
    [InlineData("Production", true, false)]
    [InlineData("Production", false, false)]
    [InlineData("Staging", true, false)]
    [InlineData("Staging", false, false)]
    [InlineData("Custom", true, false)]
    public async Task Sample_data_requires_opt_in_and_an_allowed_environment(
        string environmentName, bool includeSampleData, bool expectedToSeed)
    {
        using var db = TestDbContextFactory.CreateInMemory();

        await SeedDevelopmentAsync(db, environmentName, includeSampleData);

        (await db.Users.CountAsync()).Should().Be(expectedToSeed ? 2 : 0);
        (await db.Teams.CountAsync()).Should().Be(expectedToSeed ? 1 : 0);
        (await db.TeamPermissions.CountAsync()).Should().Be(expectedToSeed ? 2 : 0);
        (await db.Spaces.CountAsync()).Should().Be(expectedToSeed ? 2 : 0);
        (await db.TeamSpaces.CountAsync()).Should().Be(expectedToSeed ? 2 : 0);
        (await db.Resources.CountAsync()).Should().Be(expectedToSeed ? 4 : 0);
        (await db.ResourceConfigs.CountAsync()).Should().Be(expectedToSeed ? 4 : 0);
        (await db.ReservationSeries.CountAsync()).Should().Be(expectedToSeed ? 3 : 0);
        (await db.Reservations.CountAsync()).Should().Be(expectedToSeed ? 3 : 0);
        (await db.ReservationEvents.CountAsync()).Should().Be(expectedToSeed ? 3 : 0);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Development_seed_preserves_existing_user_profile_and_permissions(bool isActive, bool isAdmin)
    {
        using var db = TestDbContextFactory.CreateInMemory();
        var originalTime = new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var existing = new User
        {
            IamId = "sandbox-10001",
            Name = "Existing Name",
            Email = "existing@example.test",
            Kerberos = "existingkerb",
            IsAdmin = isAdmin,
            IsActive = isActive,
            CreatedAt = originalTime,
            UpdatedAt = originalTime.AddDays(1),
            LastLoginAt = originalTime.AddHours(1),
        };
        db.Users.Add(existing);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        await SeedDevelopmentAsync(db);

        var saved = await db.Users.AsNoTracking().SingleAsync(user => user.IamId == existing.IamId);
        saved.Should().BeEquivalentTo(existing);
        db.ChangeTracker.Clear();

        await SeedDevelopmentAsync(db);

        var repeated = await db.Users.AsNoTracking().SingleAsync(user => user.IamId == existing.IamId);
        repeated.Should().BeEquivalentTo(saved);
    }

    [Fact]
    public async Task Fixtures_have_valid_relationships_forms_hours_and_no_payment_data()
    {
        using var db = TestDbContextFactory.CreateInMemory();
        await SeedDevelopmentAsync(db);
        db.ChangeTracker.Clear();

        var resources = await db.Resources.Include(resource => resource.ParentResource).ToListAsync();
        var lab = resources.Single(resource => resource.Slug == "resnick-lab-2215");
        lab.IsReservable.Should().BeFalse();
        var bench = resources.Single(resource => resource.Slug == "resnick-bench-a3");
        bench.ParentResourceId.Should().Be(lab.Id);
        bench.SpaceId.Should().Be(lab.SpaceId);
        bench.TeamId.Should().Be(lab.TeamId);
        bench.PublicAccess.Should().BeNull();
        bench.ApprovalMode.Should().Be("manual");
        (await db.Users.AnyAsync(user => user.IsAdmin)).Should().BeFalse();
        var manager = await db.Users.SingleAsync(user => user.IamId == "sandbox-10002");
        (await db.TeamPermissions.Where(permission => permission.UserId == manager.Id).Select(permission => permission.Role).ToListAsync())
            .Should().BeEquivalentTo(new[] { TeamRole.Admin, TeamRole.Approver });
        var team = await db.Teams.SingleAsync();
        team.PaymentsTeamSlug.Should().BeNull();
        team.PaymentsApiKeySecretName.Should().BeNull();

        foreach (var config in await db.ResourceConfigs.ToListAsync())
        {
            config.PublishedAt.Should().NotBeNull();
            config.PublishedByUserId.Should().Be(manager.Id);
            FormDefinitionValidator.TryParse(config.FormSchemaVersion, config.FormJson, out _, out var error).Should().BeTrue(error);
            using var details = JsonDocument.Parse(config.DetailsJson);
            details.RootElement.GetProperty("billingRates").GetArrayLength().Should().Be(0);
            details.RootElement.GetProperty("openingHours").GetProperty("monday")[0].GetProperty("start").GetString().Should().Be("08:00");
        }
        var bookings = await db.Reservations.Include(reservation => reservation.ReservationSeries)
            .ThenInclude(series => series.ResourceConfig).OrderBy(reservation => reservation.StartsAt).ToListAsync();
        bookings.Select(booking => booking.Status).Should().Equal("approved", "pending", "approved");
        var zone = TimeZoneInfo.FindSystemTimeZoneById("America/Los_Angeles");
        var localToday = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(team.CreatedAt, zone).DateTime);
        var firstDay = localToday.AddDays(7);
        while (firstDay.DayOfWeek != DayOfWeek.Monday) firstDay = firstDay.AddDays(1);
        bookings.Select(booking => TimeZoneInfo.ConvertTime(booking.StartsAt, zone).DateTime)
            .Should().Equal(firstDay.ToDateTime(new TimeOnly(10, 0)), firstDay.AddDays(2).ToDateTime(new TimeOnly(9, 0)), firstDay.AddDays(4).ToDateTime(new TimeOnly(13, 0)));
        foreach (var booking in bookings)
        {
            booking.EndsAt.Should().BeAfter(booking.StartsAt);
            booking.BillingStatus.Should().Be("skipped");
            booking.Amount.Should().BeNull();
            booking.BillingPreparedAt.Should().BeNull();
            booking.PaymentsInvoiceId.Should().BeNull();
            booking.BillingDispatchStartedAt.Should().BeNull();
            booking.ReservationSeries.ResourceConfig.ResourceId.Should().Be(booking.ReservationSeries.ResourceId);
            using var responses = JsonDocument.Parse(booking.ReservationSeries.FormResponsesJson);
            responses.RootElement.GetProperty("purpose").GetString().Should().Be(booking.ReservationSeries.Title);
            var history = await db.ReservationEvents.SingleAsync(entry => entry.ReservationId == booking.Id);
            history.ReservationRevision.Should().Be(booking.Revision);
        }
    }

    [Fact]
    public async Task Repeated_seeding_preserves_edits_dates_and_published_configs_without_duplicates()
    {
        using var db = TestDbContextFactory.CreateInMemory();
        await SeedDevelopmentAsync(db);
        var resource = await db.Resources.SingleAsync(resource => resource.Slug == "resnick-1155");
        resource.Description = "Edited description";
        resource.IsActive = false;
        var booking = await db.Reservations.OrderBy(reservation => reservation.StartsAt).FirstAsync();
        booking.Status = "canceled";
        var originalStart = booking.StartsAt;
        var config = await db.ResourceConfigs.SingleAsync(config => config.ResourceId == resource.Id);
        var originalConfig = config.FormJson;
        // Make the anchor old to prove reruns do not slide dates forward.
        (await db.Teams.SingleAsync()).CreatedAt = DateTimeOffset.UtcNow.AddYears(-1);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        await SeedDevelopmentAsync(db);
        db.ChangeTracker.Clear();

        (await db.Users.CountAsync()).Should().Be(2);
        (await db.Teams.CountAsync()).Should().Be(1);
        (await db.TeamPermissions.CountAsync()).Should().Be(2);
        (await db.TeamSpaces.CountAsync()).Should().Be(2);
        (await db.Resources.CountAsync()).Should().Be(4);
        (await db.ResourceConfigs.CountAsync()).Should().Be(4);
        (await db.ReservationSeries.CountAsync()).Should().Be(3);
        (await db.Reservations.CountAsync()).Should().Be(3);
        (await db.ReservationEvents.CountAsync()).Should().Be(3);
        var savedResource = await db.Resources.FindAsync(resource.Id);
        savedResource!.Description.Should().Be("Edited description");
        savedResource.IsActive.Should().BeFalse();
        var savedBooking = await db.Reservations.FindAsync(booking.Id);
        savedBooking!.Status.Should().Be("canceled");
        savedBooking.StartsAt.Should().Be(originalStart);
        (await db.ResourceConfigs.FindAsync(config.Id))!.FormJson.Should().Be(originalConfig);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Renamed_fixture_resources_keep_their_identity_edits_and_config_snapshots(bool legacyMetadata)
    {
        using var db = TestDbContextFactory.CreateInMemory();
        await SeedDevelopmentAsync(db);
        var resources = await db.Resources.ToListAsync();
        var originalIds = resources.Select(resource => resource.Id).ToArray();
        var configIds = await db.ReservationSeries.Select(series => series.ResourceConfigId).ToArrayAsync();
        foreach (var resource in resources)
        {
            resource.Slug = $"renamed-{resource.Id}";
            resource.Name = $"Renamed fixture {resource.Id}";
            resource.NameKey = resource.Name.ToUpperInvariant();
            resource.Description = "Staff edits";
            if (resource.ParentResourceId == null) resource.PublicAccess = "availability";
        }
        if (legacyMetadata)
        {
            var seedType = typeof(AppDbContext).Assembly.GetType("Server.Core.Data.BookingSeedData")!;
            var legacyDetails = (string)seedType.GetField("DetailsJson", BindingFlags.NonPublic | BindingFlags.Static)!.GetRawConstantValue()!;
            foreach (var config in await db.ResourceConfigs.ToListAsync()) config.DetailsJson = legacyDetails;
        }
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        await SeedDevelopmentAsync(db);
        db.ChangeTracker.Clear();
        await SeedDevelopmentAsync(db);
        db.ChangeTracker.Clear();

        (await db.Resources.Select(resource => resource.Id).ToArrayAsync()).Should().BeEquivalentTo(originalIds);
        (await db.Resources.ToListAsync()).Should().OnlyContain(resource =>
            resource.Slug == $"renamed-{resource.Id}" && resource.Name == $"Renamed fixture {resource.Id}" &&
            resource.Description == "Staff edits" && (resource.ParentResourceId != null || resource.PublicAccess == "availability"));
        (await db.ResourceConfigs.CountAsync()).Should().Be(legacyMetadata ? 8 : 4);
        (await db.ReservationSeries.Select(series => series.ResourceConfigId).ToArrayAsync()).Should().BeEquivalentTo(configIds);
        (await db.ReservationSeries.CountAsync()).Should().Be(3);
        (await db.Reservations.CountAsync()).Should().Be(3);
    }

    private static Task SeedDevelopmentAsync(AppDbContext db, string environmentName = "Development", bool includeSampleData = true)
    {
        // Exercise only seeding with the in-memory provider; InitializeAsync applies migrations.
        var initializer = new DbInitializer(db, NullLogger<DbInitializer>.Instance, new TestEnvironment(environmentName));
        var seed = typeof(DbInitializer).GetMethod("SeedDevelopmentAsync", BindingFlags.Instance | BindingFlags.NonPublic)!;
        return (Task)seed.Invoke(initializer, new object[] { includeSampleData, CancellationToken.None })!;
    }

    private sealed class TestEnvironment(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "Server.Tests";
        public string ContentRootPath { get; set; } = string.Empty;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
