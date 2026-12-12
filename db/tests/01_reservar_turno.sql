-- Tests unitarios de dbo.ReservarTurno con tSQLt.
-- FakeTable reemplaza cada tabla por una copia vacía y sin constraints, así
-- cada test prueba solo la lógica del procedimiento con datos mínimos.
-- tSQLt corre cada test dentro de una transacción y la deshace al final.

EXEC tSQLt.NewTestClass 'ReservarTurnoTests';
GO

CREATE OR ALTER PROCEDURE ReservarTurnoTests.SetUp
AS
BEGIN
    EXEC tSQLt.FakeTable @TableName = 'dbo.Profesionales';
    EXEC tSQLt.FakeTable @TableName = 'dbo.Pacientes';
    EXEC tSQLt.FakeTable @TableName = 'dbo.Turnos', @Identity = 1, @Defaults = 1;

    INSERT INTO dbo.Profesionales (Id, Nombre, Especialidad, DuracionTurnoMin, Activo)
    VALUES (1, N'Treinta', N'Clínica', 30, 1),
           (2, N'Veinte', N'Traumatología', 20, 1),
           (9, N'De licencia', N'Clínica', 30, 0);

    INSERT INTO dbo.Pacientes (Id, Dni, Nombre)
    VALUES (1, '30111222', N'Paciente Uno'),
           (2, '30111223', N'Paciente Dos');
END;
GO

-- "Ahora" en todos los tests: miércoles 10/03/2027 09:00.

CREATE OR ALTER PROCEDURE ReservarTurnoTests.[test reserva valida guarda el turno con el fin segun la duracion]
AS
BEGIN
    DECLARE @TurnoId INT;

    EXEC dbo.ReservarTurno @ProfesionalId = 2, @PacienteId = 1, @Inicio = '2027-03-15T10:00:00', @Ahora = '2027-03-10T09:00:00', @TurnoId = @TurnoId OUTPUT;

    SELECT ProfesionalId, PacienteId, Inicio, Fin, Estado INTO #Actual FROM dbo.Turnos;
    SELECT TOP (0) * INTO #Esperado FROM #Actual;
    INSERT INTO #Esperado VALUES (2, 1, '2027-03-15T10:00:00', '2027-03-15T10:20:00', 'reservado');

    EXEC tSQLt.AssertEqualsTable '#Esperado', '#Actual';
    EXEC tSQLt.AssertNotEquals NULL, @TurnoId, @Message = N'Tiene que devolver el id del turno';
END;
GO

CREATE OR ALTER PROCEDURE ReservarTurnoTests.[test rechaza profesional inactivo]
AS
BEGIN
    EXEC tSQLt.ExpectException @ExpectedErrorNumber = 50001;

    EXEC dbo.ReservarTurno @ProfesionalId = 9, @PacienteId = 1, @Inicio = '2027-03-15T10:00:00', @Ahora = '2027-03-10T09:00:00';
END;
GO

CREATE OR ALTER PROCEDURE ReservarTurnoTests.[test rechaza paciente inexistente]
AS
BEGIN
    EXEC tSQLt.ExpectException @ExpectedErrorNumber = 50006;

    EXEC dbo.ReservarTurno @ProfesionalId = 1, @PacienteId = 999, @Inicio = '2027-03-15T10:00:00', @Ahora = '2027-03-10T09:00:00';
END;
GO

CREATE OR ALTER PROCEDURE ReservarTurnoTests.[test rechaza un turno que empieza justo ahora]
AS
BEGIN
    EXEC tSQLt.ExpectException @ExpectedErrorNumber = 50002;

    EXEC dbo.ReservarTurno @ProfesionalId = 1, @PacienteId = 1, @Inicio = '2027-03-10T09:00:00', @Ahora = '2027-03-10T09:00:00';
END;
GO

CREATE OR ALTER PROCEDURE ReservarTurnoTests.[test rechaza sabado]
AS
BEGIN
    EXEC tSQLt.ExpectException @ExpectedErrorNumber = 50003;

    EXEC dbo.ReservarTurno @ProfesionalId = 1, @PacienteId = 1, @Inicio = '2027-03-13T10:00:00', @Ahora = '2027-03-10T09:00:00';
END;
GO

CREATE OR ALTER PROCEDURE ReservarTurnoTests.[test rechaza antes de las 8]
AS
BEGIN
    EXEC tSQLt.ExpectException @ExpectedErrorNumber = 50003;

    EXEC dbo.ReservarTurno @ProfesionalId = 1, @PacienteId = 1, @Inicio = '2027-03-15T07:30:00', @Ahora = '2027-03-10T09:00:00';
END;
GO

CREATE OR ALTER PROCEDURE ReservarTurnoTests.[test acepta el ultimo turno que termina a las 20 en punto]
AS
BEGIN
    EXEC dbo.ReservarTurno @ProfesionalId = 1, @PacienteId = 1, @Inicio = '2027-03-15T19:30:00', @Ahora = '2027-03-10T09:00:00';

    DECLARE @Fin DATETIME2(0) = (SELECT Fin FROM dbo.Turnos);
    DECLARE @FinEsperado DATETIME2(0) = '2027-03-15T20:00:00';
    EXEC tSQLt.AssertEquals @FinEsperado, @Fin;
END;
GO

CREATE OR ALTER PROCEDURE ReservarTurnoTests.[test rechaza un turno que empieza a las 20]
AS
BEGIN
    EXEC tSQLt.ExpectException @ExpectedErrorNumber = 50003;

    EXEC dbo.ReservarTurno @ProfesionalId = 1, @PacienteId = 1, @Inicio = '2027-03-15T20:00:00', @Ahora = '2027-03-10T09:00:00';
END;
GO

CREATE OR ALTER PROCEDURE ReservarTurnoTests.[test rechaza horario fuera de la grilla del profesional]
AS
BEGIN
    -- Grilla de 20 minutos: 08:00, 08:20, 08:40... 08:30 no existe.
    EXEC tSQLt.ExpectException @ExpectedErrorNumber = 50007;

    EXEC dbo.ReservarTurno @ProfesionalId = 2, @PacienteId = 1, @Inicio = '2027-03-15T08:30:00', @Ahora = '2027-03-10T09:00:00';
END;
GO

CREATE OR ALTER PROCEDURE ReservarTurnoTests.[test rechaza superposicion parcial con un turno del profesional]
AS
BEGIN
    -- Un turno viejo de 10:15 a 10:45 (de cuando la grilla era otra) pisa el de 10:30.
    INSERT INTO dbo.Turnos (ProfesionalId, PacienteId, Inicio, Fin) VALUES (1, 2, '2027-03-15T10:15:00', '2027-03-15T10:45:00');

    EXEC tSQLt.ExpectException @ExpectedErrorNumber = 50004;

    EXEC dbo.ReservarTurno @ProfesionalId = 1, @PacienteId = 1, @Inicio = '2027-03-15T10:30:00', @Ahora = '2027-03-10T09:00:00';
END;
GO

CREATE OR ALTER PROCEDURE ReservarTurnoTests.[test un turno cancelado no bloquea el horario]
AS
BEGIN
    INSERT INTO dbo.Turnos (ProfesionalId, PacienteId, Inicio, Fin, Estado, CanceladoEn)
    VALUES (1, 2, '2027-03-15T10:00:00', '2027-03-15T10:30:00', 'cancelado', '2027-03-11T08:00:00');

    EXEC dbo.ReservarTurno @ProfesionalId = 1, @PacienteId = 1, @Inicio = '2027-03-15T10:00:00', @Ahora = '2027-03-10T09:00:00';

    DECLARE @Reservados INT = (SELECT COUNT(*) FROM dbo.Turnos WHERE Estado = 'reservado');
    EXEC tSQLt.AssertEquals 1, @Reservados;
END;
GO

CREATE OR ALTER PROCEDURE ReservarTurnoTests.[test rechaza paciente con otro turno superpuesto]
AS
BEGIN
    -- 10:00-10:30 con el profesional 1 y 10:20-10:40 con el 2.
    INSERT INTO dbo.Turnos (ProfesionalId, PacienteId, Inicio, Fin) VALUES (1, 1, '2027-03-15T10:00:00', '2027-03-15T10:30:00');

    EXEC tSQLt.ExpectException @ExpectedErrorNumber = 50005;

    EXEC dbo.ReservarTurno @ProfesionalId = 2, @PacienteId = 1, @Inicio = '2027-03-15T10:20:00', @Ahora = '2027-03-10T09:00:00';
END;
GO

CREATE OR ALTER PROCEDURE ReservarTurnoTests.[test si falla no deja nada a medio guardar]
AS
BEGIN
    INSERT INTO dbo.Turnos (ProfesionalId, PacienteId, Inicio, Fin) VALUES (1, 2, '2027-03-15T10:00:00', '2027-03-15T10:30:00');

    BEGIN TRY
        EXEC dbo.ReservarTurno @ProfesionalId = 1, @PacienteId = 1, @Inicio = '2027-03-15T10:00:00', @Ahora = '2027-03-10T09:00:00';
    END TRY
    BEGIN CATCH
        -- Se espera el error 50004; lo que importa es lo que quedó en la tabla.
    END CATCH;

    DECLARE @Turnos INT = (SELECT COUNT(*) FROM dbo.Turnos);
    EXEC tSQLt.AssertEquals 1, @Turnos;
END;
GO

CREATE OR ALTER PROCEDURE ReservarTurnoTests.[test el dia de la semana no depende de DATEFIRST]
AS
BEGIN
    -- Con DATEFIRST 7 (domingo primero, típico de servidores en inglés) el
    -- lunes 15/03 tiene que seguir siendo día hábil.
    SET DATEFIRST 7;

    EXEC dbo.ReservarTurno @ProfesionalId = 1, @PacienteId = 1, @Inicio = '2027-03-15T10:00:00', @Ahora = '2027-03-10T09:00:00';

    DECLARE @Turnos INT = (SELECT COUNT(*) FROM dbo.Turnos);
    EXEC tSQLt.AssertEquals 1, @Turnos;
END;
GO
