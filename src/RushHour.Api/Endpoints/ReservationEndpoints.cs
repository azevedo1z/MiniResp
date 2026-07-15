using RushHour.Api.Abstractions;

namespace RushHour.Api.Endpoints;

public static class ReservationEndpoints
{
    public static IEndpointRouteBuilder MapReservationEndpoints(this IEndpointRouteBuilder app)
    {
        // The contended endpoint. Today it just decrements inventory; the interesting
        // design work (holds/TTL, idempotency, waiting room, payment) hangs off here.
        app.MapPost("/events/{id}/reservations", async (string id, ReserveRequest request, IInventoryStore inventory, CancellationToken ct) =>
        {
            if (request.Quantity <= 0)
                return Results.BadRequest(new ReserveError("invalid_quantity", 0));

            var quantity = request.Quantity;
            var result = await inventory.TryReserveAsync(id, quantity, ct);

            return result.Status switch
            {
                ReserveStatus.Reserved => Results.Ok(new ReserveResponse(id, quantity, result.Remaining)),
                ReserveStatus.SoldOut => Results.Conflict(new ReserveError("sold_out", result.Remaining)),
                ReserveStatus.NotFound => Results.NotFound(),
                _ => Results.Problem("Unexpected reservation status.")
            };
        });

        return app;
    }

    private sealed record ReserveRequest(int Quantity);

    private sealed record ReserveResponse(string EventId, int Quantity, int Remaining);

    private sealed record ReserveError(string Error, int Remaining);
}
