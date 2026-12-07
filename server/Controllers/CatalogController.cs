using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Server.Models.Catalog;
using Server.Services;

namespace Server.Controllers;

[ApiController]
[AllowAnonymous]
[Route("api/catalog")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class CatalogController(ResourceCatalogService catalog) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<CatalogResponse>> GetCatalog(CancellationToken cancellationToken = default)
        => Ok(await catalog.GetCatalog(cancellationToken));

    [HttpGet("resources/{id:int}")]
    public async Task<ActionResult<CatalogResourceResponse>> GetResource(int id, CancellationToken cancellationToken = default)
    {
        var resource = (await catalog.GetCatalog(cancellationToken)).Resources.SingleOrDefault(resource => resource.Id == id);
        return resource == null ? NotFound() : Ok(resource);
    }
}
