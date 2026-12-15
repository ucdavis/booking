using System.Security.Claims;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Server.Controllers;
using Server.Core.Domain;
using Server.Models.Resources;

namespace Server.Tests.Controllers;

public class ResourcesControllerTests
{
    [Theory]
    [InlineData("availability", null, false, true, true, true)]
    [InlineData("details", null, false, true, true, true)]
    [InlineData("none", null, false, true, true, false)]
    [InlineData("none", TeamRole.Admin, false, true, true, true)]
    [InlineData("none", TeamRole.Editor, false, true, true, true)]
    [InlineData("none", TeamRole.Viewer, false, true, true, true)]
    [InlineData("none", TeamRole.Approver, false, true, true, true)]
    [InlineData("none", null, true, true, true, true)]
    [InlineData("availability", null, false, false, true, false)]
    [InlineData("details", null, false, false, true, false)]
    [InlineData("none", null, false, false, true, false)]
    [InlineData("none", TeamRole.Admin, false, false, true, false)]
    [InlineData("availability", TeamRole.Editor, false, false, true, false)]
    [InlineData("details", TeamRole.Viewer, false, false, true, false)]
    [InlineData("none", TeamRole.Approver, false, false, true, false)]
    [InlineData("availability", null, true, false, true, false)]
    [InlineData("availability", TeamRole.Admin, false, false, false, false)]
    [InlineData("details", null, true, false, false, false)]
    public async Task Resource_endpoints_apply_root_visibility_and_current_database_permissions(
        string visibility, TeamRole? role, bool siteAdmin, bool spaceActive, bool userActive, bool expectedAccess)
    {
        using var db = TestDbContextFactory.CreateInMemory();
        var user = new User { IamId = "reader", Name = "Reader", IsAdmin = siteAdmin, IsActive = userActive };
        var team = new Team { Name = "Facilities", Slug = "facilities" };
        var space = new Space { Name = "Building", Slug = "building", TimeZoneId = "America/Los_Angeles", IsActive = spaceActive };
        Resource Create(string name, Resource? parent = null)
        {
            var resource = new Resource
            {
                Name = name, NameKey = name, Slug = name, Category = "room", Team = team,
                Space = space, UpdatedByUser = user, ParentResource = parent,
                PublicAccess = parent == null ? visibility : null,
            };
            db.Resources.Add(resource);
            return resource;
        }
        var root = Create("Root");
        root.IsReservable = false;
        var child = Create("Child", root);
        var nested = Create("Nested", child);
        var inactiveChild = Create("Inactive child", root);
        inactiveChild.IsActive = false;
        if (role != null)
        {
            db.TeamPermissions.Add(new TeamPermission { Team = team, User = user, Role = role.Value });
        }
        // Membership of a different team and an administrator claim must not grant access.
        db.TeamPermissions.Add(new TeamPermission
        {
            Team = new Team { Name = "Other", Slug = "other" }, User = user, Role = TeamRole.Admin,
        });
        await db.SaveChangesAsync();
        var ids = new[] { root.Id, child.Id, nested.Id };
        db.ChangeTracker.Clear();
        var controller = new ResourcesController(db, NullLogger<ResourcesController>.Instance, new TestEnvironment())
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(
                        [new Claim("ucdPersonIAMID", "reader"), new Claim(ClaimTypes.Role, "Admin")], "TestAuth")),
                },
            },
        };

        foreach (var id in ids)
        {
            var result = await controller.GetResource(id);
            if (expectedAccess)
            {
                var response = result.Result.Should().BeOfType<OkObjectResult>().Subject.Value.Should()
                    .BeOfType<BookingResourceResponse>().Subject;
                response.Id.Should().Be(id);
                response.Children.Select(resource => resource.Id).Should().BeEquivalentTo(
                    id == root.Id ? [child.Id] : id == child.Id ? [nested.Id] : Array.Empty<int>());
            }
            else
            {
                result.Result.Should().BeOfType<NotFoundObjectResult>();
            }
        }
        (await controller.GetResource(inactiveChild.Id)).Result.Should().BeOfType<NotFoundObjectResult>();
        var directoryResult = await controller.GetResources();
        var directory = directoryResult.Result.Should().BeOfType<OkObjectResult>().Subject.Value.Should()
            .BeOfType<List<ResourceDirectoryResponse>>().Subject;
        directory.Select(resource => resource.Id).Should().BeEquivalentTo(expectedAccess ? ids : Array.Empty<int>());
        var counts = (await controller.GetCount()).Result.Should().BeOfType<OkObjectResult>()
            .Subject.Value.Should().BeOfType<ResourceDirectoryCountResponse>().Subject;
        counts.Types.Sum(type => type.Count).Should().Be(directory.Count);
        counts.Locations.Sum(location => location.Count).Should().Be(directory.Count);
        if (expectedAccess)
        {
            counts.Types.Should().ContainSingle().Which.Category.Should().Be("room");
            counts.Locations.Should().ContainSingle().Which.SpaceId.Should().Be(space.Id);
        }
        db.ChangeTracker.Entries().Should().BeEmpty();

        if (visibility == "none" && expectedAccess)
        {
            var savedUser = await db.Users.FindAsync(user.Id);
            savedUser!.IsAdmin = false;
            db.TeamPermissions.RemoveRange(db.TeamPermissions.Where(permission => permission.TeamId == team.Id));
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
            (await controller.GetResource(nested.Id)).Result.Should().BeOfType<NotFoundObjectResult>();
            var revokedDirectory = (await controller.GetResources()).Result.Should().BeOfType<OkObjectResult>()
                .Subject.Value.Should().BeOfType<List<ResourceDirectoryResponse>>().Subject;
            revokedDirectory.Should().BeEmpty();
        }
    }

    [Fact]
    public async Task Count_groups_custom_categories_case_insensitively_and_locations_by_id()
    {
        using var db = TestDbContextFactory.CreateInMemory();
        var user = new User { IamId = "reader", Name = "Reader" };
        var team = new Team { Name = "Team", Slug = "team" };
        var first = new Space { Name = "Building", Slug = "first", TimeZoneId = "America/Los_Angeles" };
        var second = new Space { Name = "Building", Slug = "second", TimeZoneId = "America/Los_Angeles" };
        foreach (var (category, space) in new[] { ("Custom Instrument", first), ("custom instrument", first), ("Room", second) })
        {
            db.Resources.Add(new Resource
            {
                Name = category, NameKey = category, Slug = category, Category = category,
                Team = team, Space = space, UpdatedByUser = user,
            });
        }
        await db.SaveChangesAsync();
        var controller = new ResourcesController(db, NullLogger<ResourcesController>.Instance, new TestEnvironment())
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("ucdPersonIAMID", "reader")], "TestAuth")),
                },
            },
        };

        var counts = (await controller.GetCount()).Result.Should().BeOfType<OkObjectResult>()
            .Subject.Value.Should().BeOfType<ResourceDirectoryCountResponse>().Subject;
        counts.Types.Select(type => (type.Category, type.Count)).Should()
            .Equal(("custom instrument", 2), ("room", 1));
        counts.Locations.Select(location => (location.SpaceId, location.Count)).Should()
            .Equal((first.Id, 2), (second.Id, 1));
    }

    [Theory]
    [InlineData("inactive-resource")]
    [InlineData("inactive-parent")]
    [InlineData("inactive-space")]
    [InlineData("missing-parent")]
    [InlineData("cycle")]
    public async Task GetResource_rejects_invalid_ancestor_branches_even_for_site_administrators(string scenario)
    {
        using var db = TestDbContextFactory.CreateInMemory();
        var user = new User { IamId = "admin", Name = "Admin", IsAdmin = true };
        var team = new Team { Name = "Facilities", Slug = "facilities" };
        var space = new Space { Name = "Building", Slug = "building", TimeZoneId = "America/Los_Angeles" };
        var root = new Resource
        {
            Name = "Root", NameKey = "ROOT", Slug = "root", Category = "room", Team = team,
            Space = space, UpdatedByUser = user, PublicAccess = "availability",
        };
        var child = new Resource
        {
            Name = "Child", NameKey = "CHILD", Slug = "child", Category = "bench", Team = team,
            Space = space, UpdatedByUser = user, ParentResource = root, PublicAccess = null,
        };
        db.Resources.AddRange(root, child);
        await db.SaveChangesAsync();
        if (scenario == "inactive-parent") root.IsActive = false;
        if (scenario == "inactive-resource") child.IsActive = false;
        if (scenario == "inactive-space") space.IsActive = false;
        if (scenario == "missing-parent") child.ParentResourceId = int.MaxValue;
        if (scenario == "cycle") root.ParentResourceId = child.Id;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var controller = new ResourcesController(db, NullLogger<ResourcesController>.Instance, new TestEnvironment())
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("ucdPersonIAMID", "admin")], "TestAuth")),
                },
            },
        };

        (await controller.GetResource(child.Id)).Result.Should().BeOfType<NotFoundObjectResult>();
        var directory = (await controller.GetResources()).Result.Should().BeOfType<OkObjectResult>()
            .Subject.Value.Should().BeOfType<List<ResourceDirectoryResponse>>().Subject;
        directory.Should().NotContain(resource => resource.Id == child.Id);
        var counts = (await controller.GetCount()).Result.Should().BeOfType<OkObjectResult>()
            .Subject.Value.Should().BeOfType<ResourceDirectoryCountResponse>().Subject;
        counts.Types.Sum(type => type.Count).Should().Be(directory.Count);
        counts.Locations.Sum(location => location.Count).Should().Be(directory.Count);
        db.ChangeTracker.Entries().Should().BeEmpty();
    }

    [Fact]
    public async Task GetResources_filters_inherited_visibility_inactive_branches_and_nonreservable_leaves()
    {
        using var db = TestDbContextFactory.CreateInMemory();
        var user = new User { IamId = "reader", Name = "Reader" };
        var team = new Team { Name = "Facilities", Slug = "facilities" };
        var space = new Space { Name = "Active building", Slug = "active", TimeZoneId = "America/Los_Angeles" };
        Resource Create(string name, Resource? parent = null, bool reservable = true,
            bool active = true, string visibility = "availability")
        {
            var resource = new Resource
            {
                Name = name, NameKey = name, Slug = name, Category = "room", Team = team,
                Space = space, UpdatedByUser = user, ParentResource = parent,
                IsReservable = reservable, IsActive = active,
                PublicAccess = parent == null ? visibility : null,
            };
            db.Resources.Add(resource);
            return resource;
        }

        var room = Create("A room");
        var hidden = Create("Hidden root", visibility: "none");
        Create("Hidden child", hidden);
        var container = Create("B container", reservable: false, visibility: "details");
        var child = Create("C child", container);
        Create("Inactive container child", container, active: false);
        var nested = Create("D nested", child);
        var inactiveBranch = Create("Inactive root", active: false);
        Create("Child under inactive root", inactiveBranch);
        Create("Empty container", reservable: false);
        var inactiveChildren = Create("Only inactive children", reservable: false);
        Create("Inactive child", inactiveChildren, active: false);
        Create("Inactive building room").Space = new Space
        {
            Name = "Inactive building", Slug = "inactive", TimeZoneId = "America/Los_Angeles", IsActive = false,
        };
        // A nonreservable intermediary must still carry root visibility to deeper descendants.
        var intermediary = Create("Intermediary", container, reservable: false);
        var deeper = Create("E deeper", intermediary, reservable: false);
        var leaf = Create("F leaf", deeper);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var controller = new ResourcesController(db, NullLogger<ResourcesController>.Instance, new TestEnvironment())
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("ucdPersonIAMID", "reader")], "TestAuth")),
                },
            },
        };

        var result = await controller.GetResources();

        var rows = result.Result.Should().BeOfType<OkObjectResult>().Subject.Value.Should()
            .BeOfType<List<ResourceDirectoryResponse>>().Subject;
        rows.Select(row => row.Id).Should().Equal(room.Id, container.Id, child.Id, nested.Id, deeper.Id, leaf.Id);
        rows.Single(row => row.Id == container.Id).IsReservable.Should().BeFalse();
        rows.Single(row => row.Id == nested.Id).ParentName.Should().Be("C child");
        rows.Should().OnlyContain(row => row.Building == "Active building");

        var detailResult = await controller.GetResource(container.Id);
        var detail = detailResult.Result.Should().BeOfType<OkObjectResult>().Subject.Value.Should()
            .BeOfType<BookingResourceResponse>().Subject;
        detail.IsReservable.Should().BeFalse();
        detail.Children.Select(resource => resource.Id).Should().Equal(child.Id);
        var childSummary = detail.Children.Single();
        childSummary.ParentName.Should().Be(container.Name);
        childSummary.Name.Should().Be(child.Name);
        childSummary.Building.Should().Be(space.Name);
        childSummary.SpaceId.Should().Be(space.Id);
        childSummary.Category.Should().Be("room");
        childSummary.IsReservable.Should().BeTrue();
        childSummary.RequiresApproval.Should().BeTrue();
        db.ChangeTracker.Entries().Should().BeEmpty();
    }

    [Theory]
    [InlineData(true, true, true, true)]
    [InlineData(false, true, true, true)]
    [InlineData(true, false, true, false)]
    [InlineData(true, true, false, false)]
    public async Task GetResource_trusts_authentication_for_public_access_and_requires_active_resources_and_locations(
        bool userActive, bool resourceActive, bool spaceActive, bool expectedSuccess)
    {
        using var db = TestDbContextFactory.CreateInMemory();
        var user = new User { IamId = "reader", Name = "Reader", IsActive = userActive };
        var resource = new Resource
        {
            Name = "Room 1155", NameKey = "ROOM 1155", Slug = "room-1155", Category = "room",
            Description = "Meeting room", Capacity = 20, IsActive = resourceActive,
            Space = new Space { Name = "Resnick Center", Slug = "resnick", TimeZoneId = "America/Los_Angeles", IsActive = spaceActive },
            Team = new Team { Name = "Facilities", Slug = "facilities" }, UpdatedByUser = user,
        };
        db.Resources.Add(resource);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var controller = new ResourcesController(db, NullLogger<ResourcesController>.Instance, new TestEnvironment())
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("ucdPersonIAMID", "reader")], "TestAuth")),
                },
            },
        };

        var result = await controller.GetResource(resource.Id);

        if (expectedSuccess)
        {
            var response = result.Result.Should().BeOfType<OkObjectResult>().Subject.Value.Should()
                .BeOfType<BookingResourceResponse>().Subject;
            response.Id.Should().Be(resource.Id);
            response.Name.Should().Be("Room 1155");
            response.Building.Should().Be("Resnick Center");
            response.Category.Should().Be("room");
            response.Capacity.Should().Be(20);
            response.Description.Should().Be("Meeting room");
            response.IsReservable.Should().BeTrue();
            response.Children.Should().BeEmpty();
            (await controller.GetResource(int.MaxValue)).Result.Should().BeOfType<NotFoundObjectResult>();
        }
        else
        {
            result.Result.Should().BeOfType<NotFoundObjectResult>();
        }
        db.ChangeTracker.Entries().Should().BeEmpty();
    }

    private sealed class TestEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Production;
        public string ApplicationName { get; set; } = "Server.Tests";
        public string ContentRootPath { get; set; } = "/";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
