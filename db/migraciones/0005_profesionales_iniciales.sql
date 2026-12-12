-- Datos de arranque para poder usar la API apenas se levanta.
-- Duraciones distintas a propósito: cada una arma una grilla diferente.
SET IDENTITY_INSERT dbo.Profesionales ON;

INSERT INTO dbo.Profesionales (Id, Nombre, Especialidad, DuracionTurnoMin, Activo)
VALUES
    (1, N'Laura Méndez', N'Clínica médica', 30, 1),
    (2, N'Martín Ríos', N'Traumatología', 20, 1),
    (3, N'Sofía Paz', N'Kinesiología', 45, 1),
    (4, N'Pablo Gómez', N'Dermatología', 15, 0);

SET IDENTITY_INSERT dbo.Profesionales OFF;
GO
