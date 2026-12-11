using Microsoft.Data.SqlClient;

namespace Turnos.Api.Datos;

public sealed class Conexiones(IConfiguration configuracion)
{
    private readonly string _connectionString = configuracion.GetConnectionString("Turnos")
        ?? throw new InvalidOperationException("Falta ConnectionStrings:Turnos");

    public string ConnectionString => _connectionString;

    public async Task<SqlConnection> AbrirAsync(CancellationToken ct)
    {
        var conexion = new SqlConnection(_connectionString);
        await conexion.OpenAsync(ct);
        return conexion;
    }
}
