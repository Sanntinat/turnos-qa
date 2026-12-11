using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Testcontainers.MsSql;

namespace Turnos.Tests.Integracion;

/// <summary>
/// Levanta un SQL Server 2022 real en Docker (Testcontainers) y la API en
/// memoria apuntando a él. El reloj es falso y arranca el miércoles
/// 10/03/2027 a las 09:00 hora argentina, así los tests no dependen del día
/// en que se corren.
/// </summary>
public sealed class ApiFixture : IAsyncLifetime
{
    public static readonly DateTimeOffset Arranque = new(2027, 3, 10, 12, 0, 0, TimeSpan.Zero);

    private readonly MsSqlContainer _sql = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();

    private WebApplicationFactory<Program>? _fabrica;
    private int _ultimoDni = 40_000_000;

    public RelojDePrueba Reloj { get; } = new() { Ahora = Arranque };

    public HttpClient Cliente { get; private set; } = null!;

    public string ConnectionString { get; private set; } = "";

    public async Task InitializeAsync()
    {
        await _sql.StartAsync();

        ConnectionString = new SqlConnectionStringBuilder(_sql.GetConnectionString())
        {
            InitialCatalog = "Turnos",
        }.ConnectionString;

        _fabrica = new WebApplicationFactory<Program>().WithWebHostBuilder(web =>
        {
            web.UseSetting("ConnectionStrings:Turnos", ConnectionString);
            web.ConfigureServices(servicios =>
            {
                servicios.RemoveAll<TimeProvider>();
                servicios.AddSingleton<TimeProvider>(Reloj);
            });
        });

        Cliente = _fabrica.CreateClient();
    }

    public async Task DisposeAsync()
    {
        if (_fabrica is not null)
        {
            await _fabrica.DisposeAsync();
        }

        await _sql.DisposeAsync();
    }

    /// <summary>DNI único por test, para que los tests no se pisen entre sí.</summary>
    public string NuevoDni() => Interlocked.Increment(ref _ultimoDni).ToString();
}

[CollectionDefinition(Nombre)]
public sealed class ColeccionApi : ICollectionFixture<ApiFixture>
{
    public const string Nombre = "API con SQL Server";
}

/// <summary>Reloj que los tests mueven a mano, para adelante o para atrás.</summary>
public sealed class RelojDePrueba : TimeProvider
{
    public DateTimeOffset Ahora { get; set; }

    public override DateTimeOffset GetUtcNow() => Ahora;
}
