using DbUp;

namespace Turnos.Api.Datos;

/// <summary>
/// Aplica los scripts de db/migraciones en orden. DbUp guarda cuáles ya
/// corrieron en la tabla SchemaVersions, así que es seguro llamarlo en cada arranque.
/// </summary>
public static class Migrador
{
    public static void Migrar(string connectionString, ILogger logger)
    {
        EnsureDatabase.For.SqlDatabase(connectionString);

        var resultado = DeployChanges.To
            .SqlDatabase(connectionString)
            .WithScriptsEmbeddedInAssembly(typeof(Migrador).Assembly, nombre => nombre.StartsWith("Migraciones.", StringComparison.Ordinal))
            .WithTransactionPerScript()
            .LogToNowhere()
            .Build()
            .PerformUpgrade();

        if (!resultado.Successful)
        {
            throw new InvalidOperationException($"Falló la migración {resultado.ErrorScript?.Name}", resultado.Error);
        }

        foreach (var script in resultado.Scripts)
        {
            logger.LogInformation("Migración aplicada: {Script}", script.Name);
        }
    }
}
