using Dapper;
using Turnos.Api.Datos;
using Turnos.Api.Dominio;
using Turnos.Api.Endpoints;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi(opciones => opciones.AddDocumentTransformer((documento, _, _) =>
{
    documento.Info.Title = "turnos-qa";
    documento.Info.Description = "API de turnos de un consultorio, hecha para practicar QA sobre SQL Server.";
    return Task.CompletedTask;
}));
builder.Services.AddProblemDetails();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<Reloj>();
builder.Services.AddSingleton<Conexiones>();

var app = builder.Build();

if (!app.Configuration.GetValue("Migraciones:Omitir", false))
{
    var conexiones = app.Services.GetRequiredService<Conexiones>();
    Migrador.Migrar(conexiones.ConnectionString, app.Logger);
}

// Un JSON mal formado llega como BadHttpRequestException. Sin esto el
// manejador de excepciones lo convertía en 500 (lo encontró la colección de Postman).
app.UseExceptionHandler(new ExceptionHandlerOptions
{
    StatusCodeSelector = ex => ex is BadHttpRequestException malPedido
        ? malPedido.StatusCode
        : StatusCodes.Status500InternalServerError,
});
app.UseStatusCodePages();

app.MapOpenApi();

app.MapGet("/salud", async (Conexiones db, CancellationToken ct) =>
{
    await using var conexion = await db.AbrirAsync(ct);
    await conexion.ExecuteScalarAsync<int>(new CommandDefinition("SELECT 1", cancellationToken: ct));
    return Results.Ok(new { estado = "ok", baseDeDatos = "ok" });
})
.WithTags("Salud")
.WithSummary("Verifica que la API y la base respondan.");

app.MapProfesionales();
app.MapPacientes();
app.MapTurnos();

app.Run();

/// <summary>Visible para WebApplicationFactory en los tests de integración.</summary>
public partial class Program;
