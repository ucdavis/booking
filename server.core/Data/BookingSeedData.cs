using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Server.Core.Domain;

namespace Server.Core.Data;

// Called only after DbInitializer's environment and opt-in checks.
internal sealed class BookingSeedData(AppDbContext db)
{
    private const string TimeZoneId = "America/Los_Angeles";
    private static readonly Guid RoomSubmissionKey = Guid.Parse("f693020c-4eef-4ee1-a844-232279382101");
    private static readonly Guid BenchSubmissionKey = Guid.Parse("f693020c-4eef-4ee1-a844-232279382102");
    private static readonly Guid ProjectorSubmissionKey = Guid.Parse("f693020c-4eef-4ee1-a844-232279382103");
    private const string FormJson = """
        {"fields":[{"id":"purpose","type":"textarea","label":"Purpose","validation":{"required":true}}]}
        """;
    private const string DetailsJson = """
        {"schemaVersion":1,"billingRates":[],"openingHours":{
          "monday":[{"start":"08:00","end":"18:00"}],
          "tuesday":[{"start":"08:00","end":"18:00"}],
          "wednesday":[{"start":"08:00","end":"18:00"}],
          "thursday":[{"start":"08:00","end":"18:00"}],
          "friday":[{"start":"08:00","end":"18:00"}],"saturday":[],"sunday":[]}}
        """;

    public async Task SeedAsync(CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var requester = await GetUserAsync("sandbox-10001", "Sample User", "sample", now, ct);
        var manager = await GetUserAsync("sandbox-10002", "Basic User", "basic", now, ct);
        var team = await db.Teams.SingleOrDefaultAsync(team => team.Slug == "demo-booking", ct);
        if (team == null)
        {
            team = new Team { Slug = "demo-booking", Name = "Demo Booking Team", CreatedAt = now, UpdatedAt = now };
            db.Teams.Add(team);
        }
        foreach (var role in new[] { TeamRole.Admin, TeamRole.Approver })
        {
            if (!await db.TeamPermissions.AnyAsync(permission => permission.TeamId == team.Id &&
                permission.UserId == manager.Id && permission.Role == role, ct))
            {
                db.TeamPermissions.Add(new TeamPermission { Team = team, User = manager, Role = role });
            }
        }

        // Submission keys and the bench's parent link survive staff edits to names
        // and slugs. Prefer these existing fixture identities over slug lookups.
        var fixtureKeys = new[] { RoomSubmissionKey, BenchSubmissionKey, ProjectorSubmissionKey };
        var fixtures = await db.ReservationSeries.Where(series => fixtureKeys.Contains(series.SubmissionKey))
            .Include(series => series.Resource).ThenInclude(resource => resource.ParentResource)
            .ToDictionaryAsync(series => series.SubmissionKey, series => series.Resource, ct);
        var resnick = await GetSpaceAsync("demo-resnick", "Resnick Center", "1142 Shields Drive, Davis, CA 95616", team, now, ct);
        var mondavi = await GetSpaceAsync("demo-rmi", "Robert Mondavi Institute", "392 Old Davis Road, Davis, CA 95616", team, now, ct);
        var room = await GetResourceAsync("resnick-1155", "Room 1155", "room", 20,
            "Flexible conference room with hybrid meeting technology.", resnick, team, manager, now, ct,
            existing: fixtures.GetValueOrDefault(RoomSubmissionKey));
        var lab = await GetResourceAsync("resnick-lab-2215", "Teaching Lab 2215", "room", 24,
            "Teaching lab with an independently reservable shared bench.", resnick, team, manager, now, ct, isReservable: false,
            existing: fixtures.GetValueOrDefault(BenchSubmissionKey)?.ParentResource);
        var bench = await GetResourceAsync("resnick-bench-a3", "Bench A3", "bench", 2,
            "Shared wet-lab bench with access to standard utilities.", resnick, team, manager, now, ct, parent: lab,
            existing: fixtures.GetValueOrDefault(BenchSubmissionKey));
        var projector = await GetResourceAsync("rmi-portable-projector", "Portable Projector", "equipment", null,
            "Portable projector kit for presentations and events.", mondavi, team, manager, now, ct,
            existing: fixtures.GetValueOrDefault(ProjectorSubmissionKey));

        var roomConfig = await GetConfigAsync(room, "resnick-1155", manager, now, ct);
        await GetConfigAsync(lab, "resnick-lab-2215", manager, now, ct);
        var benchConfig = await GetConfigAsync(bench, "resnick-bench-a3", manager, now, ct);
        var projectorConfig = await GetConfigAsync(projector, "rmi-portable-projector", manager, now, ct);

        // Keep the original anchor on restart, including when restoring a missing fixture.
        var zone = TimeZoneInfo.FindSystemTimeZoneById(TimeZoneId);
        var firstDay = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(team.CreatedAt, zone).DateTime).AddDays(7);
        while (firstDay.DayOfWeek != DayOfWeek.Monday)
        {
            firstDay = firstDay.AddDays(1);
        }
        await AddReservationAsync(RoomSubmissionKey, room, roomConfig,
            requester, firstDay, new TimeOnly(10, 0), 90, "Project planning meeting", "approved", now, zone, ct);
        await AddReservationAsync(BenchSubmissionKey, bench, benchConfig,
            requester, firstDay.AddDays(2), new TimeOnly(9, 0), 180, "Sample preparation", "pending", now, zone, ct);
        await AddReservationAsync(ProjectorSubmissionKey, projector, projectorConfig,
            requester, firstDay.AddDays(4), new TimeOnly(13, 0), 120, "Graduate research symposium", "approved", now, zone, ct);

        // EF saves the entire new graph in one transaction on relational providers.
        // No intermediate saves means a failed insert cannot leave half a fixture set.
        await db.SaveChangesAsync(ct);
    }

    private async Task<User> GetUserAsync(string iamId, string name, string kerberos, DateTimeOffset now, CancellationToken ct)
    {
        var user = await db.Users.SingleOrDefaultAsync(user => user.IamId == iamId, ct);
        if (user != null) return user;
        user = new User
        {
            IamId = iamId, Name = name, Email = $"{kerberos}@example.test", Kerberos = kerberos,
            CreatedAt = now, UpdatedAt = now,
        };
        db.Users.Add(user);
        return user;
    }

    private async Task<Space> GetSpaceAsync(string slug, string name, string address, Team team, DateTimeOffset now, CancellationToken ct)
    {
        var space = await db.Spaces.SingleOrDefaultAsync(space => space.Slug == slug, ct);
        if (space == null)
        {
            space = new Space
            {
                Slug = slug, Name = name, Address = address, TimeZoneId = TimeZoneId,
                Description = "Fictional development fixture based on the resource browser mock data.",
                CreatedAt = now, UpdatedAt = now,
            };
            db.Spaces.Add(space);
        }
        if (!await db.TeamSpaces.AnyAsync(link => link.TeamId == team.Id && link.SpaceId == space.Id, ct))
        {
            db.TeamSpaces.Add(new TeamSpace { Team = team, Space = space });
        }
        return space;
    }

    private async Task<Resource> GetResourceAsync(string slug, string name, string category, int? capacity,
        string description, Space space, Team team, User manager, DateTimeOffset now, CancellationToken ct,
        Resource? parent = null, bool isReservable = true, Resource? existing = null)
    {
        var resource = existing ?? await db.Resources.SingleOrDefaultAsync(resource => resource.SpaceId == space.Id && resource.Slug == slug, ct);
        if (resource != null)
        {
            if (resource.TeamId != team.Id)
            {
                throw new InvalidOperationException($"The demo resource '{slug}' belongs to another team; seeding was not saved.");
            }
            return resource;
        }
        resource = new Resource
        {
            Slug = slug, Name = name, NameKey = name.ToUpperInvariant(), Category = category,
            Capacity = capacity, Description = description, Space = space, Team = team, ParentResource = parent,
            PublicAccess = parent == null ? "details" : null, IsReservable = isReservable,
            ApprovalMode = parent == null ? "automatic" : "manual", UpdatedByUser = manager,
            CreatedAt = now, UpdatedAt = now,
        };
        db.Resources.Add(resource);
        return resource;
    }

    private async Task<ResourceConfig> GetConfigAsync(Resource resource, string fixtureSlug, User manager, DateTimeOffset now, CancellationToken ct)
    {
        var config = await db.ResourceConfigs.Where(config => config.ResourceId == resource.Id && config.PublishedAt != null)
            .OrderByDescending(config => config.Version).FirstOrDefaultAsync(ct);
        // Upgrade only our untouched legacy seed settings, through a new immutable version.
        if (config != null && (config.FormJson != FormJson || config.DetailsJson != DetailsJson)) return config;
        var details = JsonNode.Parse(DetailsJson)!;
        var metadata = fixtureSlug switch
        {
            "resnick-1155" => new { floor = "First floor", features = new[] { "Video conferencing", "Display", "Whiteboard" } },
            "resnick-lab-2215" or "resnick-bench-a3" => new { floor = "Second floor", features = new[] { "Sink", "Gas", "Power", "Chemical hood nearby" } },
            "rmi-portable-projector" => new { floor = "Equipment desk · First floor", features = new[] { "HDMI adapter", "Tripod screen", "Carry case" } },
            _ => throw new InvalidOperationException("Unknown development resource metadata."),
        };
        details["catalog"] = JsonSerializer.SerializeToNode(metadata);
        var lastVersion = await db.ResourceConfigs.Where(config => config.ResourceId == resource.Id)
            .Select(config => (int?)config.Version).MaxAsync(ct) ?? 0;
        config = new ResourceConfig
        {
            Resource = resource, Version = lastVersion + 1, FormSchemaVersion = 1, FormJson = FormJson,
            DetailsJson = details.ToJsonString(), CreatedByUser = manager, PublishedByUser = manager,
            CreatedAt = now, UpdatedAt = now, PublishedAt = now,
        };
        db.ResourceConfigs.Add(config);
        return config;
    }

    private async Task AddReservationAsync(Guid submissionKey, Resource resource, ResourceConfig config, User requester,
        DateOnly day, TimeOnly time, int minutes, string purpose, string status, DateTimeOffset now, TimeZoneInfo zone, CancellationToken ct)
    {
        // Existing series (and user-edited occurrences) are never rewritten or recreated.
        if (await db.ReservationSeries.AnyAsync(series => series.SubmissionKey == submissionKey, ct)) return;
        var localStart = day.ToDateTime(time, DateTimeKind.Unspecified);
        var start = new DateTimeOffset(localStart, zone.GetUtcOffset(localStart));
        var series = new ReservationSeries
        {
            Resource = resource, ResourceConfig = config, RequesterUser = requester, CreatedByUser = requester,
            Title = purpose, FormResponsesJson = JsonSerializer.Serialize(new { purpose }),
            TimeZoneId = TimeZoneId, SubmissionKey = submissionKey, CreatedAt = now,
        };
        var reservation = new Reservation
        {
            ReservationSeries = series, OccurrenceNumber = 1, StartsAt = start, EndsAt = start.AddMinutes(minutes),
            Status = status, DecidedAt = status == "approved" ? now : null,
            // Automatic approval has no human decider. Billing is deliberately excluded.
            BillingStatus = "skipped", BillingDueAt = start, CreatedAt = now, UpdatedAt = now,
        };
        db.Reservations.Add(reservation);
        db.ReservationEvents.Add(new ReservationEvent
        {
            Reservation = reservation, ReservationRevision = 1, EventType = "created",
            ActorUser = requester, ActorName = requester.Name, OccurredAt = now,
            DetailsJson = JsonSerializer.Serialize(new { status, purpose, source = "development-seed" }),
        });
    }
}
