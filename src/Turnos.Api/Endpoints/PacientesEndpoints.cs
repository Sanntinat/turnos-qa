using Dapper;
using Microsoft.Data.SqlClient;
using Turnos.Api.Datos;
using Turnos.Api.Dominio;

namespace Turnos.Api.Endpoints;

public static class PacientesEndpoints
{
    private const string Columnas = "Id, Dni, Nombre, Email, CreadoEn";

    public static void MapPacientes(this IEndpointRouteBuilder app)
    {
        var grupo = app.MapGroup("/pacientes").WithTags("Pacientes");

        grupo.MapPost("/", async (NuevoPaciente? pedido, Conexiones db, CancellationToken ct) =>
        {
            var errores = Validaciones.ValidarPaciente(pedido);
            if (errores.Count > 0)
            {
                return Results.ValidationProblem(errores);
            }

            await using var conexion = await db.AbrirAsync(ct);
            try
            {
                var paciente = await conexion.QuerySingleAsync<Paciente>(new CommandDefinition(
                    $"""
                    INSERT INTO dbo.Pacientes (Dni, Nombre, Email)
                    OUTPUT inserted.{Columnas.Replace(", ", ", inserted.", StringComparison.Ordinal)}
                    VALUES (@Dni, @Nombre, @Email)
                    """,
                    new
                    {
                        pedido!.Dni,
                        Nombre = Validaciones.NormalizarNombre(pedido.Nombre!),
                        Email = string.IsNullOrWhiteSpace(pedido.Email) ? null : pedido.Email.Trim().ToLowerInvariant(),
                    },
                    cancellationToken: ct));
                return Results.Created($"/pacientes/{paciente.Id}", paciente);
            }
            catch (SqlException ex) when (ErroresDeNegocio.EsDuplicado(ex))
            {
                return ErroresDeNegocio.Problema(StatusCodes.Status409Conflict, "DNI_DUPLICADO", "Ya hay un paciente con ese DNI.");
            }
        })
        .WithSummary("Da de alta un paciente.");

        grupo.MapGet("/{id:int}", async (int id, Conexiones db, CancellationToken ct) =>
        {
            await using var conexion = await db.AbrirAsync(ct);
            var paciente = await conexion.QuerySingleOrDefaultAsync<Paciente>(new CommandDefinition(
                $"SELECT {Columnas} FROM dbo.Pacientes WHERE Id = @id",
                new { id },
                cancellationToken: ct));
            return paciente is null
                ? ErroresDeNegocio.Problema(StatusCodes.Status404NotFound, "PACIENTE_INEXISTENTE", "No hay un paciente con ese id.")
                : Results.Ok(paciente);
        })
        .WithSummary("Devuelve un paciente.");

        grupo.MapGet("/", async (string? dni, Conexiones db, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(dni))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["dni"] = ["Buscá por DNI: /pacientes?dni=30111222"],
                });
            }

            await using var conexion = await db.AbrirAsync(ct);
            var pacientes = await conexion.QueryAsync<Paciente>(new CommandDefinition(
                $"SELECT {Columnas} FROM dbo.Pacientes WHERE Dni = @dni",
                new { dni = new DbString { Value = dni, IsAnsi = true, Length = 8 } },
                cancellationToken: ct));
            return Results.Ok(pacientes);
        })
        .WithSummary("Busca pacientes por DNI.");
    }
}
