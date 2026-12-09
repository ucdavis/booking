using System.Security.Claims;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Server.Controllers;
using Server.Core.Domain;
using Server.Models.Resources;

namespace Server.Tests.Controllers;

public class ResourcesControllerTests
{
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
        var controller = new ResourcesController(db)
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
    [InlineData(false, true, true, false)]
    [InlineData(true, false, true, false)]
    [InlineData(true, true, false, false)]
    public async Task GetResource_returns_numeric_resource_summary_only_for_active_accounts_and_locations(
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
        var controller = new ResourcesController(db)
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
        else if (!userActive)
        {
            result.Result.Should().BeOfType<ForbidResult>();
            (await controller.GetResources()).Result.Should().BeOfType<ForbidResult>();
        }
        else
        {
            result.Result.Should().BeOfType<NotFoundObjectResult>();
        }
        db.ChangeTracker.Entries().Should().BeEmpty();
    }

    [Fact]
    public async Task GetResource_requires_iam_identity()
    {
        using var db = TestDbContextFactory.CreateInMemory();
        var controller = new ResourcesController(db)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
        };

        (await controller.GetResource(4)).Result.Should().BeOfType<ForbidResult>();
        (await controller.GetResources()).Result.Should().BeOfType<ForbidResult>();
    }
}
