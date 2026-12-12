using Turnos.Api.Dominio;

namespace Turnos.Tests.Unitarios;

public class ValidacionesTests
{
    [Theory]
    [InlineData("1234567")]
    [InlineData("30111222")]
    public void Dni_de_7_u_8_digitos_es_valido(string dni)
    {
        var errores = Validaciones.ValidarPaciente(new NuevoPaciente(dni, "Ana Torres", null));

        Assert.Empty(errores);
    }

    [Theory]
    [InlineData("123456", "6 dígitos")]
    [InlineData("123456789", "9 dígitos")]
    [InlineData("30.111.222", "con puntos")]
    [InlineData("3011122A", "con letras")]
    [InlineData(" 30111222", "con espacio adelante")]
    public void Dni_invalido_se_rechaza(string dni, string caso)
    {
        var errores = Validaciones.ValidarPaciente(new NuevoPaciente(dni, "Ana Torres", null));

        Assert.True(errores.ContainsKey("dni"), $"Debería rechazar un DNI {caso}");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("A")]
    public void Nombre_vacio_o_de_una_letra_se_rechaza(string? nombre)
    {
        var errores = Validaciones.ValidarPaciente(new NuevoPaciente("30111222", nombre, null));

        Assert.True(errores.ContainsKey("nombre"));
    }

    [Fact]
    public void Nombre_de_120_caracteres_pasa_y_de_121_no()
    {
        var limite = Validaciones.ValidarPaciente(new NuevoPaciente("30111222", new string('a', 120), null));
        var pasado = Validaciones.ValidarPaciente(new NuevoPaciente("30111222", new string('a', 121), null));

        Assert.Empty(limite);
        Assert.True(pasado.ContainsKey("nombre"));
    }

    [Theory]
    [InlineData("ana@mail.com", true)]
    [InlineData("ana.torres+turnos@mail.com.ar", true)]
    [InlineData("ana@mail", false)]
    [InlineData("ana mail.com", false)]
    [InlineData("@mail.com", false)]
    public void Email_opcional_se_valida_si_viene(string email, bool valido)
    {
        var errores = Validaciones.ValidarPaciente(new NuevoPaciente("30111222", "Ana Torres", email));

        Assert.Equal(valido, !errores.ContainsKey("email"));
    }

    [Fact]
    public void Sin_cuerpo_devuelve_un_solo_error()
    {
        Assert.Single(Validaciones.ValidarPaciente(null));
        Assert.Single(Validaciones.ValidarReserva(null));
    }

    [Fact]
    public void Reserva_completa_es_valida()
    {
        var errores = Validaciones.ValidarReserva(new NuevaReserva(1, 1, new DateTime(2027, 3, 15, 10, 30, 0)));

        Assert.Empty(errores);
    }

    [Fact]
    public void Reserva_sin_datos_marca_los_tres_campos()
    {
        var errores = Validaciones.ValidarReserva(new NuevaReserva(null, 0, null));

        Assert.Equal(["inicio", "pacienteId", "profesionalId"], errores.Keys.Order());
    }

    [Fact]
    public void Reserva_en_utc_se_rechaza_porque_seria_ambigua()
    {
        var errores = Validaciones.ValidarReserva(new NuevaReserva(1, 1, new DateTime(2027, 3, 15, 13, 30, 0, DateTimeKind.Utc)));

        Assert.True(errores.ContainsKey("inicio"));
    }

    [Fact]
    public void Reserva_con_segundos_se_rechaza()
    {
        var errores = Validaciones.ValidarReserva(new NuevaReserva(1, 1, new DateTime(2027, 3, 15, 10, 30, 15)));

        Assert.True(errores.ContainsKey("inicio"));
    }

    [Fact]
    public void NormalizarNombre_colapsa_espacios()
    {
        Assert.Equal("Ana María Torres", Validaciones.NormalizarNombre("  Ana   María\tTorres "));
    }
}
