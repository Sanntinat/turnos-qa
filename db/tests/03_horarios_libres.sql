-- Tests unitarios de dbo.HorariosLibres con tSQLt.

EXEC tSQLt.NewTestClass 'HorariosLibresTests';
GO

CREATE OR ALTER PROCEDURE HorariosLibresTests.SetUp
AS
BEGIN
    EXEC tSQLt.FakeTable @TableName = 'dbo.Profesionales';
    EXEC tSQLt.FakeTable @TableName = 'dbo.Turnos';

    INSERT INTO dbo.Profesionales (Id, Nombre, Especialidad, DuracionTurnoMin, Activo)
    VALUES (1, N'Cuarenta y cinco', N'Kinesiología', 45, 1),
           (2, N'Quince', N'Dermatología', 15, 1),
           (9, N'De licencia', N'Clínica', 30, 0);
END;
GO

CREATE OR ALTER PROCEDURE HorariosLibresTests.[test un dia vacio tiene la grilla completa]
AS
BEGIN
    -- 12 horas de atención: 16 turnos de 45 minutos y 48 de 15.
    DECLARE @De45 INT = (SELECT COUNT(*) FROM dbo.HorariosLibres(1, '2027-03-15'));
    DECLARE @De15 INT = (SELECT COUNT(*) FROM dbo.HorariosLibres(2, '2027-03-15'));

    EXEC tSQLt.AssertEquals 16, @De45;
    EXEC tSQLt.AssertEquals 48, @De15;
END;
GO

CREATE OR ALTER PROCEDURE HorariosLibresTests.[test el primer y el ultimo horario]
AS
BEGIN
    DECLARE @Primero DATETIME2(0), @UltimoFin DATETIME2(0);
    SELECT @Primero = MIN(Inicio), @UltimoFin = MAX(Fin) FROM dbo.HorariosLibres(1, '2027-03-15');

    -- AssertEquals compara sql_variant: el esperado tiene que ser del mismo tipo.
    DECLARE @PrimeroEsperado DATETIME2(0) = '2027-03-15T08:00:00';
    DECLARE @UltimoFinEsperado DATETIME2(0) = '2027-03-15T20:00:00';

    EXEC tSQLt.AssertEquals @PrimeroEsperado, @Primero;
    EXEC tSQLt.AssertEquals @UltimoFinEsperado, @UltimoFin;
END;
GO

CREATE OR ALTER PROCEDURE HorariosLibresTests.[test un turno reservado saca su horario y los que pisa]
AS
BEGIN
    -- Un turno de 10:00 a 10:30 (otra grilla) pisa los de 09:30-10:15 y 10:15-11:00.
    INSERT INTO dbo.Turnos (Id, ProfesionalId, PacienteId, Inicio, Fin, Estado)
    VALUES (1, 1, 1, '2027-03-15T10:00:00', '2027-03-15T10:30:00', 'reservado');

    DECLARE @Libres INT = (SELECT COUNT(*) FROM dbo.HorariosLibres(1, '2027-03-15'));
    EXEC tSQLt.AssertEquals 14, @Libres;
END;
GO

CREATE OR ALTER PROCEDURE HorariosLibresTests.[test los cancelados no ocupan lugar]
AS
BEGIN
    INSERT INTO dbo.Turnos (Id, ProfesionalId, PacienteId, Inicio, Fin, Estado)
    VALUES (1, 1, 1, '2027-03-15T08:00:00', '2027-03-15T08:45:00', 'cancelado');

    DECLARE @Libres INT = (SELECT COUNT(*) FROM dbo.HorariosLibres(1, '2027-03-15'));
    EXEC tSQLt.AssertEquals 16, @Libres;
END;
GO

CREATE OR ALTER PROCEDURE HorariosLibresTests.[test fin de semana y profesional inactivo no tienen horarios]
AS
BEGIN
    DECLARE @Domingo INT = (SELECT COUNT(*) FROM dbo.HorariosLibres(1, '2027-03-14'));
    DECLARE @Inactivo INT = (SELECT COUNT(*) FROM dbo.HorariosLibres(9, '2027-03-15'));

    EXEC tSQLt.AssertEquals 0, @Domingo;
    EXEC tSQLt.AssertEquals 0, @Inactivo;
END;
GO
