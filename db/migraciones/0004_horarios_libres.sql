-- Horarios libres de un profesional en una fecha.
-- Arma la grilla del día con GENERATE_SERIES (SQL Server 2022) y descarta
-- los horarios que pisan un turno reservado.
CREATE OR ALTER FUNCTION dbo.HorariosLibres (@ProfesionalId INT, @Fecha DATE)
RETURNS TABLE
AS
RETURN
    WITH Grilla AS (
        SELECT
            p.Id AS ProfesionalId,
            p.DuracionTurnoMin,
            DATEADD(MINUTE, s.value * p.DuracionTurnoMin, DATEADD(HOUR, 8, CAST(@Fecha AS DATETIME2(0)))) AS Inicio
        FROM dbo.Profesionales AS p
        CROSS APPLY GENERATE_SERIES(0, 720 / p.DuracionTurnoMin - 1) AS s
        WHERE p.Id = @ProfesionalId
          AND p.Activo = 1
          AND DATEDIFF(DAY, '19000101', @Fecha) % 7 < 5
    )
    SELECT
        g.Inicio,
        DATEADD(MINUTE, g.DuracionTurnoMin, g.Inicio) AS Fin
    FROM Grilla AS g
    WHERE NOT EXISTS (
        SELECT 1
        FROM dbo.Turnos AS t
        WHERE t.ProfesionalId = g.ProfesionalId
          AND t.Estado = 'reservado'
          AND t.Inicio < DATEADD(MINUTE, g.DuracionTurnoMin, g.Inicio)
          AND t.Fin > g.Inicio
    );
GO
