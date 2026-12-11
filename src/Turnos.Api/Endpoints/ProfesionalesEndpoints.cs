using Dapper;
using Turnos.Api.Datos;
using Turnos.Api.Dominio;

namespace Turnos.Api.Endpoints;

public static class ProfesionalesEndpoints
{
    public static void MapProfesionales(this IEndpointRouteBuilder app)
    {
        var grupo = app.MapGroup("/profesionales").WithTags("Profesionales");

        grupo.MapGet("/", async (Conexiones db, CancellationToken ct) =>
        {
            await using var conexion = await db.AbrirAsync(ct);
            var profesionales = await conexion.QueryAsync<Profesional>(new CommandDefinition(
                "SELECT Id, Nombre, Especialidad, CAST(DuracionTurnoMin AS INT) AS DuracionTurnoMin, Activo FROM dbo.Profesionales ORDER BY Id",
                cancellationToken: ct));
            return Results.Ok(profesionales);
        })
        .WithSummary("Lista los profesionales, activos e inactivos.");

        grupo.MapGet("/{id:int}", async (int id, Conexiones db, CancellationToken ct) =>
        {
            await using var conexion = await db.AbrirAsync(ct);
            var profesional = await conexion.QuerySingleOrDefaultAsync<Profesional>(new CommandDefinition(
                "SELECT Id, Nombre, Especialidad, CAST(DuracionTurnoMin AS INT) AS DuracionTurnoMin, Activo FROM dbo.Profesionales WHERE Id = @id",
                new { id },
                cancellationToken: ct));
            return profesional is null
                ? ErroresDeNegocio.Problema(StatusCodes.Status404NotFound, "PROFESIONAL_INEXISTENTE", "No hay un profesional con ese id.")
                : Results.Ok(profesional);
        })
        .WithSummary("Devuelve un profesional.");

        grupo.MapGet("/{id:int}/horarios-libres", async (int id, DateOnly? fecha, Conexiones db, CancellationToken ct) =>
        {
            if (fecha is null)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["fecha"] = ["Indicá la fecha con el formato AAAA-MM-DD."],
                });
            }

            await using var conexion = await db.AbrirAsync(ct);
            var existe = await conexion.ExecuteScalarAsync<int>(new CommandDefinition(
                "SELECT COUNT(*) FROM dbo.Profesionales WHERE Id = @id",
                new { id },
                cancellationToken: ct));
            if (existe == 0)
            {
                return ErroresDeNegocio.Problema(StatusCodes.Status404NotFound, "PROFESIONAL_INEXISTENTE", "No hay un profesional con ese id.");
            }

            var libres = await conexion.QueryAsync<HorarioLibre>(new CommandDefinition(
                "SELECT Inicio, Fin FROM dbo.HorariosLibres(@id, @fecha) ORDER BY Inicio",
                new { id, fecha = fecha.Value.ToDateTime(TimeOnly.MinValue) },
                cancellationToken: ct));
            return Results.Ok(libres);
        })
        .WithSummary("Horarios libres de un profesional en una fecha (vacío si no atiende ese día).");
    }
}
