using RushHour.Api.Abstractions;

namespace RushHour.Api.Endpoints;

public static class EventEndpoints
{
    public static IEndpointRouteBuilder MapEventEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/events");

        group.MapPost("/", async (CreateEventRequest request, IEventCatalog catalog, IInventoryStore inventory, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(request.Name))
                return Results.BadRequest("Name is required.");

            if (request.Capacity <= 0)
                return Results.BadRequest("Capacity must be greater than zero.");

            var @event = await catalog.CreateAsync(request.Name, request.Capacity, ct);
            await inventory.InitializeAsync(@event.Id, @event.Capacity, ct);

            return Results.Created($"/events/{@event.Id}", @event);
        });

        group.MapGet("/{id}", async (string id, IEventCatalog catalog, IInventoryStore inventory, CancellationToken ct) =>
        {
            var @event = await catalog.GetAsync(id, ct);

            if (@event is null)
                return Results.NotFound();

            var available = await inventory.GetAvailableAsync(id, ct) ?? 0;
            return Results.Ok(new EventView(@event.Id, @event.Name, @event.Capacity, available));
        });

        return app;
    }

    private sealed record CreateEventRequest(string Name, int Capacity);

    private sealed record EventView(string Id, string Name, int Capacity, int Available);
}
