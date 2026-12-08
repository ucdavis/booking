using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Server.Core.Domain;

namespace Server.Core.Data;

// Sample booking records only. This never calls migrations or external calendar/payment services.
internal static class BookingDevelopmentSeed
{
    private const string TeamSlug = "demo-booking";
    private const string TimeZoneId = "America/Los_Angeles";
    private const string FormJson = """{"fields":[{"id":"purpose","type":"input","label":"Purpose"}]}""";
    private static readonly DateTimeOffset CreatedAt = new(2026, 9, 1, 0, 0, 0, TimeSpan.Zero);

    internal static async Task SeedAsync(AppDbContext db, CancellationToken ct = default)
    {
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;

        var user = await db.Users.SingleOrDefaultAsync(user => user.IamId == "sandbox-10002", ct);
        if (user == null)
        {
            user = new User
            {
                IamId = "sandbox-10002", Name = "Basic User", Email = "basic@example.test",
                CreatedAt = CreatedAt, UpdatedAt = CreatedAt,
            };
            db.Users.Add(user);
        }

        var team = await db.Teams.SingleOrDefaultAsync(team => team.Slug == TeamSlug, ct);
        if (team == null)
        {
            team = new Team
            {
                Slug = TeamSlug, Name = "Demo Booking", CreatedAt = CreatedAt, UpdatedAt = CreatedAt,
            };
            db.Teams.Add(team);
        }
        await db.SaveChangesAsync(ct);

        // Give a new demo membership team administration, never site administration.
        // Preserve existing memberships and roles on subsequent runs.
        if (!await db.TeamPermissions.AnyAsync(p => p.TeamId == team.Id && p.UserId == user.Id, ct))
        {
            db.TeamPermissions.Add(new TeamPermission { Team = team, User = user, Role = TeamRole.Admin });
        }

        var spaces = new Dictionary<string, Space>();
        foreach (var data in Buildings)
        {
            var space = await db.Spaces.SingleOrDefaultAsync(space => space.Slug == data.Slug, ct);
            if (space == null)
            {
                space = new Space
                {
                    Slug = data.Slug, Name = data.Name, Address = data.Address,
                    TimeZoneId = TimeZoneId, CreatedAt = CreatedAt, UpdatedAt = CreatedAt,
                };
                db.Spaces.Add(space);
            }
            spaces.Add(data.Slug, space);
        }
        await db.SaveChangesAsync(ct);

        foreach (var space in spaces.Values)
        {
            if (!await db.TeamSpaces.AnyAsync(link => link.TeamId == team.Id && link.SpaceId == space.Id, ct))
            {
                db.TeamSpaces.Add(new TeamSpace { Team = team, Space = space });
            }
        }

        // Parents precede children in the catalog. Resolve actual database IDs, never assume identity values.
        var resources = new Dictionary<string, Resource>();
        foreach (var data in Resources)
        {
            var space = spaces[data.SpaceSlug];
            var resource = await db.Resources.SingleOrDefaultAsync(
                resource => resource.SpaceId == space.Id && resource.Slug == data.Slug, ct);
            if (resource == null)
            {
                // Slugs are also unique within a team in the application. A matching
                // resource at another location must not be reused for this fixture.
                if (await db.Resources.AnyAsync(resource => resource.TeamId == team.Id && resource.Slug == data.Slug, ct))
                {
                    continue;
                }
                Resource? parent = null;
                if (data.ParentSlug != null && !resources.TryGetValue(data.ParentSlug, out parent))
                {
                    continue;
                }
                if (parent != null && parent.TeamId != team.Id)
                {
                    continue;
                }
                var nameKey = data.Name.ToUpperInvariant();
                int? parentId = parent?.Id;
                // A changed slug must not recreate an existing sibling by name.
                // Skip collisions without attaching fixtures to an unrelated resource.
                if (await db.Resources.AnyAsync(resource => resource.SpaceId == space.Id &&
                    resource.ParentResourceId == parentId && resource.NameKey == nameKey, ct))
                {
                    continue;
                }
                resource = new Resource
                {
                    Slug = data.Slug, Name = data.Name, NameKey = nameKey,
                    Category = data.Category, Description = data.Description, Capacity = data.Capacity,
                    Space = space, Team = team, ParentResource = parent,
                    PublicAccess = parent == null ? "availability" : null,
                    IsReservable = data.IsReservable,
                    ApprovalMode = data.RequiresApproval ? "manual" : "automatic",
                    UpdatedByUser = user, CreatedAt = CreatedAt, UpdatedAt = CreatedAt,
                };
                db.Resources.Add(resource);
                db.ResourceConfigs.Add(new ResourceConfig
                {
                    Resource = resource, Version = 1, FormSchemaVersion = 1, FormJson = FormJson,
                    DetailsSchemaVersion = 1, DetailsJson = DetailsJson(data),
                    CreatedByUser = user, PublishedByUser = user, PublishedAt = CreatedAt,
                    CreatedAt = CreatedAt, UpdatedAt = CreatedAt,
                });
                await db.SaveChangesAsync(ct);
            }
            resources.Add(data.Slug, resource);
        }

        foreach (var data in Reservations)
        {
            if (await db.ReservationSeries.AnyAsync(series => series.SubmissionKey == data.SubmissionKey, ct))
            {
                continue;
            }

            if (!resources.TryGetValue(data.ResourceSlug, out var resource))
            {
                continue;
            }
            // Do not publish a new config or assign someone else's resource to the demo team.
            if (resource.TeamId != team.Id)
            {
                continue;
            }
            var config = await db.ResourceConfigs.Where(config => config.ResourceId == resource.Id && config.PublishedAt != null)
                .OrderByDescending(config => config.Version).FirstOrDefaultAsync(ct);
            if (config == null)
            {
                continue;
            }

            var series = new ReservationSeries
            {
                Resource = resource, ResourceConfig = config, RequesterUser = user, CreatedByUser = user,
                SubmissionKey = data.SubmissionKey, Title = data.Purpose, TimeZoneId = TimeZoneId,
                FormResponsesJson = JsonSerializer.Serialize(new { purpose = data.Purpose }), CreatedAt = CreatedAt,
            };
            db.ReservationSeries.Add(series);
            db.Reservations.Add(new Reservation
            {
                ReservationSeries = series, OccurrenceNumber = 1, StartsAt = data.Start, EndsAt = data.End,
                Status = data.Status, BillingDueAt = data.End, BillingStatus = "waiting",
                DecidedByUser = data.Status == "approved" ? user : null,
                DecidedAt = data.Status == "approved" ? CreatedAt : null,
                CreatedAt = CreatedAt, UpdatedAt = CreatedAt,
            });
        }
        await db.SaveChangesAsync(ct);
        if (transaction != null)
        {
            await transaction.CommitAsync(ct);
        }
    }

    private static string DetailsJson(ResourceSeed data)
    {
        var hours = new[] { new { start = "08:00", end = "17:00" } };
        return JsonSerializer.Serialize(new
        {
            schemaVersion = 1,
            floor = data.Floor,
            features = data.Features,
            trainingRequired = data.TrainingRequired,
            openingHours = new
            {
                monday = hours, tuesday = hours, wednesday = hours, thursday = hours,
                friday = hours, saturday = hours, sunday = hours,
            },
        });
    }

    private sealed record BuildingSeed(string Slug, string Name, string Address);

    private static readonly BuildingSeed[] Buildings =
    [
        new("hunt-hall", "Hunt Hall", "One Shields Avenue, Davis, CA 95616"),
        new("resnick-center", "Resnick Center", "1142 Shields Drive, Davis, CA 95616"),
        new("robert-mondavi-institute", "Robert Mondavi Institute", "392 Old Davis Road, Davis, CA 95616"),
    ];

    private sealed record ResourceSeed
    {
        public required string Slug { get; init; }
        public required string SpaceSlug { get; init; }
        public required string Name { get; init; }
        public required string Category { get; init; }
        public required string Description { get; init; }
        public required string Floor { get; init; }
        public required string[] Features { get; init; }
        public int? Capacity { get; init; }
        public string? ParentSlug { get; init; }
        public bool RequiresApproval { get; init; }
        public bool TrainingRequired { get; init; }
        public bool IsReservable { get; init; } = true;
    }

    private static readonly ResourceSeed[] Resources =
    [
        new()
        {
            Slug = "resnick-1155",
            SpaceSlug = "resnick-center",
            Name = "Room 1155",
            Category = "Room",
            Description = "Flexible conference room with hybrid meeting technology.",
            Floor = "First floor",
            Capacity = 20,
            Features = ["Video conferencing", "Display", "Whiteboard"],
        },
        new()
        {
            Slug = "resnick-1210",
            SpaceSlug = "resnick-center",
            Name = "Room 1210",
            Category = "Room",
            Description = "Small meeting room for team discussions and interviews.",
            Floor = "First floor",
            Capacity = 10,
            Features = ["Display", "Whiteboard"],
        },
        new()
        {
            Slug = "resnick-lab-2215",
            SpaceSlug = "resnick-center",
            Name = "Teaching Lab 2215",
            Category = "Room",
            Description = "Teaching lab divided into independently reservable shared benches.",
            Floor = "Second floor",
            Capacity = 24,
            IsReservable = false,
            Features = ["Sink", "Gas", "Power", "Chemical hood nearby"],
        },
        new()
        {
            Slug = "resnick-bench-a3",
            SpaceSlug = "resnick-center",
            Name = "Bench A3",
            Category = "Bench",
            Description = "Shared wet-lab bench with access to standard utilities.",
            Floor = "Second floor",
            Capacity = 2,
            ParentSlug = "resnick-lab-2215",
            RequiresApproval = true,
            Features = ["Sink", "Gas", "Power", "Chemical hood nearby"],
        },
        new()
        {
            Slug = "resnick-bench-b1",
            SpaceSlug = "resnick-center",
            Name = "Bench B1",
            Category = "Bench",
            Description = "Shared wet-lab bench with balance and power access.",
            Floor = "Second floor",
            Capacity = 2,
            ParentSlug = "resnick-lab-2215",
            RequiresApproval = true,
            Features = ["Power", "Balance", "Sink"],
        },
        new()
        {
            Slug = "hunt-106",
            SpaceSlug = "hunt-hall",
            Name = "Room 106",
            Category = "Room",
            Description = "Classroom configured for lectures, workshops, and exams.",
            Floor = "First floor",
            Capacity = 32,
            Features = ["Projector", "Lecture capture", "Whiteboard"],
        },
        new()
        {
            Slug = "hunt-microscope-02",
            SpaceSlug = "hunt-hall",
            Name = "Microscope 02",
            Category = "Equipment",
            Description = "Compound light microscope with a digital camera attachment.",
            Floor = "Second floor",
            TrainingRequired = true,
            Features = ["Digital camera", "40× objective", "Booking required"],
        },
        new()
        {
            Slug = "rmi-lab-12",
            SpaceSlug = "robert-mondavi-institute",
            Name = "Sensory Evaluation Lab",
            Category = "Room",
            Description = "Controlled sensory evaluation space for research sessions.",
            Floor = "First floor",
            Capacity = 16,
            RequiresApproval = true,
            Features = ["Individual booths", "Controlled lighting", "Service counter"],
        },
        new()
        {
            Slug = "rmi-portable-projector",
            SpaceSlug = "robert-mondavi-institute",
            Name = "Portable Projector",
            Category = "Equipment",
            Description = "Portable projector kit for presentations and events.",
            Floor = "Equipment desk · First floor",
            Features = ["HDMI adapter", "Tripod screen", "Carry case"],
        },
        new()
        {
            Slug = "resnick-2210", SpaceSlug = "resnick-center", Name = "Room 2210",
            Category = "Room", Capacity = 30, Floor = "Second floor", Description = "Classroom.",
            Features = [],
        },
        new()
        {
            Slug = "resnick-2240", SpaceSlug = "resnick-center", Name = "Room 2240",
            Category = "Room", Capacity = 8, Floor = "Second floor", Description = "Meeting room.",
            Features = [],
        },
        new()
        {
            Slug = "resnick-3110", SpaceSlug = "resnick-center", Name = "Room 3110",
            Category = "Room", Capacity = 6, Floor = "Third floor", Description = "Collaboration room.",
            Features = [],
        },
    ];

    private sealed record ReservationSeed(Guid SubmissionKey, string ResourceSlug, string Purpose,
        DateTimeOffset Start, DateTimeOffset End, string Status);

    // Preserve the prototype dates in Pacific time. "confirmed" maps to the database's "approved" status.
    private static readonly ReservationSeed[] Reservations =
    [
        new(new Guid("bd8022da-85ad-4cf9-a509-000000000101"), "resnick-1155", "Project planning meeting",
            new DateTimeOffset(2026, 9, 29, 10, 0, 0, TimeSpan.FromHours(-7)),
            new DateTimeOffset(2026, 9, 29, 11, 30, 0, TimeSpan.FromHours(-7)), "approved"),
        new(new Guid("bd8022da-85ad-4cf9-a509-000000000102"), "resnick-bench-a3", "Sample preparation",
            new DateTimeOffset(2026, 10, 1, 9, 0, 0, TimeSpan.FromHours(-7)),
            new DateTimeOffset(2026, 10, 1, 12, 0, 0, TimeSpan.FromHours(-7)), "pending"),
        new(new Guid("bd8022da-85ad-4cf9-a509-000000000103"), "rmi-portable-projector", "Graduate research symposium",
            new DateTimeOffset(2026, 10, 4, 13, 0, 0, TimeSpan.FromHours(-7)),
            new DateTimeOffset(2026, 10, 4, 15, 0, 0, TimeSpan.FromHours(-7)), "approved"),
    ];
}
