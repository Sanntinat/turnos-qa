-- Cancela un turno reservado.
--
-- Códigos de error:
--   50010 el turno no existe
--   50011 el turno no está reservado (ya se canceló o ya se atendió)
--   50012 faltan menos de 2 horas para el turno
CREATE OR ALTER PROCEDURE dbo.CancelarTurno
    @TurnoId INT,
    @Ahora   DATETIME2(0)
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @Estado VARCHAR(10);
    DECLARE @Inicio DATETIME2(0);

    SELECT @Estado = Estado, @Inicio = Inicio
    FROM dbo.Turnos
    WHERE Id = @TurnoId;

    IF @Estado IS NULL
        THROW 50010, N'El turno no existe.', 1;

    IF @Estado <> 'reservado'
        THROW 50011, N'Solo se pueden cancelar turnos reservados.', 1;

    IF DATEDIFF(MINUTE, @Ahora, @Inicio) < 120
        THROW 50012, N'Los turnos se cancelan con al menos 2 horas de anticipación.', 1;

    UPDATE dbo.Turnos
    SET Estado = 'cancelado',
        CanceladoEn = @Ahora
    WHERE Id = @TurnoId
      AND Estado = 'reservado';
END;
GO
