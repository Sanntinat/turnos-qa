-- Reserva un turno validando todas las reglas de negocio.
--
-- Códigos de error (la API los traduce a HTTP):
--   50001 profesional inexistente o inactivo
--   50002 turno en el pasado
--   50003 fuera del horario de atención (lunes a viernes, 08:00 a 20:00)
--   50004 el profesional ya tiene un turno que se superpone
--   50005 el paciente ya tiene un turno que se superpone
--   50006 paciente inexistente
--   50007 el horario no cae en la grilla del profesional
--
-- @Ahora llega como parámetro para que los tests controlen el reloj.
-- Se usa el patrón de savepoint para poder correr dentro de una
-- transacción externa (tSQLt envuelve cada test en una).
CREATE OR ALTER PROCEDURE dbo.ReservarTurno
    @ProfesionalId INT,
    @PacienteId    INT,
    @Inicio        DATETIME2(0),
    @Ahora         DATETIME2(0),
    @TurnoId       INT = NULL OUTPUT
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @Duracion SMALLINT;
    DECLARE @Fin DATETIME2(0);
    DECLARE @MinutosDesdeApertura INT;

    SELECT @Duracion = DuracionTurnoMin
    FROM dbo.Profesionales
    WHERE Id = @ProfesionalId AND Activo = 1;

    IF @Duracion IS NULL
        THROW 50001, N'El profesional no existe o no está atendiendo.', 1;

    IF NOT EXISTS (SELECT 1 FROM dbo.Pacientes WHERE Id = @PacienteId)
        THROW 50006, N'El paciente no existe.', 1;

    IF @Inicio <= @Ahora
        THROW 50002, N'No se puede reservar un turno en el pasado.', 1;

    SET @Fin = DATEADD(MINUTE, @Duracion, @Inicio);

    -- 1900-01-01 fue lunes, así que el resto da 0 = lunes ... 6 = domingo
    -- sin depender de SET DATEFIRST ni del idioma de la sesión.
    IF DATEDIFF(DAY, '19000101', @Inicio) % 7 >= 5
       OR CAST(@Inicio AS TIME) < '08:00'
       OR CAST(@Fin AS DATE) <> CAST(@Inicio AS DATE)
       OR CAST(@Fin AS TIME) > '20:00'
        THROW 50003, N'El turno queda fuera del horario de atención (lunes a viernes, de 8 a 20).', 1;

    SET @MinutosDesdeApertura = DATEDIFF(MINUTE, DATEADD(HOUR, 8, CAST(CAST(@Inicio AS DATE) AS DATETIME2(0))), @Inicio);
    IF @MinutosDesdeApertura % @Duracion <> 0 OR DATEPART(SECOND, @Inicio) <> 0
        THROW 50007, N'El horario no coincide con la grilla del profesional.', 1;

    DECLARE @TranCount INT = @@TRANCOUNT;
    IF @TranCount = 0
        BEGIN TRANSACTION;
    ELSE
        SAVE TRANSACTION ReservarTurno;

    BEGIN TRY
        -- UPDLOCK + HOLDLOCK toma un rango bloqueado sobre los turnos del
        -- profesional: dos reservas simultáneas del mismo horario se
        -- serializan y la segunda ve a la primera.
        IF EXISTS (
            SELECT 1
            FROM dbo.Turnos WITH (UPDLOCK, HOLDLOCK)
            WHERE ProfesionalId = @ProfesionalId
              AND Estado = 'reservado'
              AND Inicio < @Fin
              AND Fin > @Inicio
        )
            THROW 50004, N'El profesional ya tiene un turno en ese horario.', 1;

        IF EXISTS (
            SELECT 1
            FROM dbo.Turnos WITH (UPDLOCK, HOLDLOCK)
            WHERE PacienteId = @PacienteId
              AND Estado = 'reservado'
              AND Inicio < @Fin
              AND Fin > @Inicio
        )
            THROW 50005, N'El paciente ya tiene otro turno en ese horario.', 1;

        INSERT INTO dbo.Turnos (ProfesionalId, PacienteId, Inicio, Fin)
        VALUES (@ProfesionalId, @PacienteId, @Inicio, @Fin);

        SET @TurnoId = CAST(SCOPE_IDENTITY() AS INT);

        IF @TranCount = 0
            COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF XACT_STATE() = -1
            ROLLBACK TRANSACTION;
        ELSE IF XACT_STATE() = 1 AND @TranCount = 0
            ROLLBACK TRANSACTION;
        ELSE IF XACT_STATE() = 1 AND @TranCount > 0
            ROLLBACK TRANSACTION ReservarTurno;

        THROW;
    END CATCH;
END;
GO
