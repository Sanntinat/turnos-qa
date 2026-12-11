-- Tests unitarios de dbo.CancelarTurno con tSQLt.

EXEC tSQLt.NewTestClass 'CancelarTurnoTests';
GO

CREATE OR ALTER PROCEDURE CancelarTurnoTests.SetUp
AS
BEGIN
    EXEC tSQLt.FakeTable @TableName = 'dbo.Turnos', @Defaults = 1;

    INSERT INTO dbo.Turnos (Id, ProfesionalId, PacienteId, Inicio, Fin, Estado, CanceladoEn)
    VALUES (1, 1, 1, '2027-03-15T10:00:00', '2027-03-15T10:30:00', 'reservado', NULL),
           (2, 1, 1, '2027-03-15T11:00:00', '2027-03-15T11:30:00', 'cancelado', '2027-03-12T09:00:00'),
           (3, 1, 1, '2027-03-08T11:00:00', '2027-03-08T11:30:00', 'atendido', NULL);
END;
GO

CREATE OR ALTER PROCEDURE CancelarTurnoTests.[test cancela y registra cuando]
AS
BEGIN
    EXEC dbo.CancelarTurno @TurnoId = 1, @Ahora = '2027-03-14T18:00:00';

    SELECT Id, Estado, CanceladoEn INTO #Actual FROM dbo.Turnos WHERE Id = 1;
    SELECT TOP (0) * INTO #Esperado FROM #Actual;
    INSERT INTO #Esperado VALUES (1, 'cancelado', '2027-03-14T18:00:00');

    EXEC tSQLt.AssertEqualsTable '#Esperado', '#Actual';
END;
GO

CREATE OR ALTER PROCEDURE CancelarTurnoTests.[test con exactamente 2 horas de anticipacion se puede]
AS
BEGIN
    EXEC dbo.CancelarTurno @TurnoId = 1, @Ahora = '2027-03-15T08:00:00';

    DECLARE @Estado VARCHAR(10) = (SELECT Estado FROM dbo.Turnos WHERE Id = 1);
    EXEC tSQLt.AssertEqualsString 'cancelado', @Estado;
END;
GO

CREATE OR ALTER PROCEDURE CancelarTurnoTests.[test con un minuto menos de 2 horas no se puede]
AS
BEGIN
    EXEC tSQLt.ExpectException @ExpectedErrorNumber = 50012;

    EXEC dbo.CancelarTurno @TurnoId = 1, @Ahora = '2027-03-15T08:01:00';
END;
GO

CREATE OR ALTER PROCEDURE CancelarTurnoTests.[test turno inexistente]
AS
BEGIN
    EXEC tSQLt.ExpectException @ExpectedErrorNumber = 50010;

    EXEC dbo.CancelarTurno @TurnoId = 999, @Ahora = '2027-03-10T09:00:00';
END;
GO

CREATE OR ALTER PROCEDURE CancelarTurnoTests.[test no se cancela dos veces]
AS
BEGIN
    EXEC tSQLt.ExpectException @ExpectedErrorNumber = 50011;

    EXEC dbo.CancelarTurno @TurnoId = 2, @Ahora = '2027-03-10T09:00:00';
END;
GO

CREATE OR ALTER PROCEDURE CancelarTurnoTests.[test no se cancela un turno atendido]
AS
BEGIN
    EXEC tSQLt.ExpectException @ExpectedErrorNumber = 50011;

    EXEC dbo.CancelarTurno @TurnoId = 3, @Ahora = '2027-03-01T09:00:00';
END;
GO
