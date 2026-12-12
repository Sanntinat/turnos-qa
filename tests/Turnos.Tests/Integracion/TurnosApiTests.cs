using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Turnos.Api.Dominio;

namespace Turnos.Tests.Integracion;

[Collection(ColeccionApi.Nombre)]
[Trait("Categoria", "Integracion")]
public class TurnosApiTests(ApiFixture api)
{
    // Laura Méndez (30 min), Martín Ríos (20 min) y Sofía Paz (45 min) vienen en la migración 0005.
    private const int Mendez = 1;
    private const int Rios = 2;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    // Cada test usa un día hábil distinto para no compartir agenda.
    private static DateTime Dia(int semanasAdelante, DayOfWeek dia, int hora, int minuto = 0)
    {
        var lunes = new DateTime(2027, 3, 15).AddDays(7 * semanasAdelante);
        return lunes.AddDays(((int)dia + 6) % 7).AddHours(hora).AddMinutes(minuto);
    }

    private async Task<int> CrearPacienteAsync()
    {
        var respuesta = await api.Cliente.PostAsJsonAsync("/pacientes", new { dni = api.NuevoDni(), nombre = "Paciente de prueba" });
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        return (await respuesta.Content.ReadFromJsonAsync<Paciente>(Json))!.Id;
    }

    private Task<HttpResponseMessage> ReservarAsync(int profesionalId, int pacienteId, DateTime inicio) =>
        api.Cliente.PostAsJsonAsync("/turnos", new { profesionalId, pacienteId, inicio = inicio.ToString("s") });

    private static async Task<string?> CodigoAsync(HttpResponseMessage respuesta)
    {
        using var doc = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        return doc.RootElement.TryGetProperty("codigo", out var codigo) ? codigo.GetString() : null;
    }

    [Fact]
    public async Task Reservar_saca_el_horario_de_los_libres()
    {
        var paciente = await CrearPacienteAsync();
        var inicio = Dia(1, DayOfWeek.Monday, 10);

        var respuesta = await ReservarAsync(Mendez, paciente, inicio);

        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        var turno = await respuesta.Content.ReadFromJsonAsync<Turno>(Json);
        Assert.Equal(inicio.AddMinutes(30), turno!.Fin);
        Assert.Equal("reservado", turno.Estado);
        Assert.Equal($"/turnos/{turno.Id}", respuesta.Headers.Location?.ToString());

        var libres = await api.Cliente.GetFromJsonAsync<List<HorarioLibre>>(
            $"/profesionales/{Mendez}/horarios-libres?fecha={inicio:yyyy-MM-dd}", Json);
        Assert.Equal(23, libres!.Count); // 24 turnos de 30 min entre 8 y 20, menos el reservado
        Assert.DoesNotContain(libres, h => h.Inicio == inicio);
    }

    [Fact]
    public async Task Reservas_simultaneas_del_mismo_horario_solo_una_gana()
    {
        // 20 pacientes distintos piden el mismo turno al mismo tiempo. El bloqueo
        // UPDLOCK/HOLDLOCK del procedimiento serializa las reservas y el índice
        // único filtrado queda de red de seguridad: tiene que entrar una sola.
        var pacientes = new List<int>();
        for (var i = 0; i < 20; i++)
        {
            pacientes.Add(await CrearPacienteAsync());
        }

        var inicio = Dia(1, DayOfWeek.Tuesday, 11);
        var respuestas = await Task.WhenAll(pacientes.Select(p => ReservarAsync(Mendez, p, inicio)));

        Assert.Single(respuestas, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Equal(19, respuestas.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        foreach (var conflicto in respuestas.Where(r => r.StatusCode == HttpStatusCode.Conflict))
        {
            Assert.Equal("PROFESIONAL_OCUPADO", await CodigoAsync(conflicto));
        }
    }

    [Fact]
    public async Task Paciente_no_puede_tener_dos_turnos_que_se_pisan_aunque_sean_con_distintos_profesionales()
    {
        var paciente = await CrearPacienteAsync();

        // Méndez 10:00-10:30 y Ríos 10:20-10:40: se pisan diez minutos.
        Assert.Equal(HttpStatusCode.Created, (await ReservarAsync(Mendez, paciente, Dia(1, DayOfWeek.Wednesday, 10))).StatusCode);
        var segundo = await ReservarAsync(Rios, paciente, Dia(1, DayOfWeek.Wednesday, 10, 20));

        Assert.Equal(HttpStatusCode.Conflict, segundo.StatusCode);
        Assert.Equal("PACIENTE_OCUPADO", await CodigoAsync(segundo));
    }

    [Fact]
    public async Task Turnos_pegados_no_se_consideran_superpuestos()
    {
        var paciente = await CrearPacienteAsync();

        // 10:00-10:30 y 10:30-11:00: uno termina cuando empieza el otro.
        Assert.Equal(HttpStatusCode.Created, (await ReservarAsync(Mendez, paciente, Dia(1, DayOfWeek.Thursday, 10))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await ReservarAsync(Mendez, paciente, Dia(1, DayOfWeek.Thursday, 10, 30))).StatusCode);
    }

    [Theory]
    [InlineData(9, 121, HttpStatusCode.OK)]
    [InlineData(10, 120, HttpStatusCode.OK)] // justo en el límite
    [InlineData(11, 119, HttpStatusCode.UnprocessableEntity)]
    [InlineData(12, 30, HttpStatusCode.UnprocessableEntity)]
    public async Task Cancelacion_exige_dos_horas_de_anticipacion(int hora, int minutosAntes, HttpStatusCode esperado)
    {
        var paciente = await CrearPacienteAsync();
        var inicio = Dia(2, DayOfWeek.Monday, hora);
        var reserva = await ReservarAsync(Mendez, paciente, inicio);
        Assert.Equal(HttpStatusCode.Created, reserva.StatusCode);
        var turno = await reserva.Content.ReadFromJsonAsync<Turno>(Json);

        // Se mueve el reloj hasta "minutosAntes" del turno (Argentina es UTC-3).
        api.Reloj.Ahora = new DateTimeOffset(inicio.AddMinutes(-minutosAntes), TimeSpan.FromHours(-3));
        try
        {
            var respuesta = await api.Cliente.PostAsync($"/turnos/{turno!.Id}/cancelacion", null);

            Assert.Equal(esperado, respuesta.StatusCode);
            if (esperado != HttpStatusCode.OK)
            {
                Assert.Equal("CANCELACION_TARDIA", await CodigoAsync(respuesta));
            }
        }
        finally
        {
            api.Reloj.Ahora = ApiFixture.Arranque;
        }
    }

    [Fact]
    public async Task Un_turno_cancelado_libera_el_horario()
    {
        var primero = await CrearPacienteAsync();
        var segundo = await CrearPacienteAsync();
        var inicio = Dia(1, DayOfWeek.Friday, 15);

        var reserva = await (await ReservarAsync(Mendez, primero, inicio)).Content.ReadFromJsonAsync<Turno>(Json);
        var cancelacion = await api.Cliente.PostAsync($"/turnos/{reserva!.Id}/cancelacion", null);
        var nuevaReserva = await ReservarAsync(Mendez, segundo, inicio);

        Assert.Equal(HttpStatusCode.OK, cancelacion.StatusCode);
        Assert.Equal(HttpStatusCode.Created, nuevaReserva.StatusCode);
    }

    [Fact]
    public async Task Turno_en_el_pasado_segun_el_reloj_del_consultorio()
    {
        // 08:30 del mismo día ya pasó (son las 09:00 en Argentina, 12:00 UTC).
        var paciente = await CrearPacienteAsync();

        var respuesta = await ReservarAsync(Mendez, paciente, new DateTime(2027, 3, 10, 8, 30, 0));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, respuesta.StatusCode);
        Assert.Equal("TURNO_EN_EL_PASADO", await CodigoAsync(respuesta));
    }

    [Fact]
    public async Task Dni_duplicado_devuelve_409()
    {
        var dni = api.NuevoDni();
        await api.Cliente.PostAsJsonAsync("/pacientes", new { dni, nombre = "Primera" });

        var repetido = await api.Cliente.PostAsJsonAsync("/pacientes", new { dni, nombre = "Segunda" });

        Assert.Equal(HttpStatusCode.Conflict, repetido.StatusCode);
        Assert.Equal("DNI_DUPLICADO", await CodigoAsync(repetido));
    }
}
