-- Esquema base del consultorio: profesionales, pacientes y turnos.
-- Las reglas que se pueden expresar como constraint viven acá; las que
-- dependen de otros registros (superposiciones, horario) viven en los
-- stored procedures de las migraciones siguientes.

CREATE TABLE dbo.Profesionales (
    Id               INT IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Profesionales PRIMARY KEY,
    Nombre           NVARCHAR(120)      NOT NULL,
    Especialidad     NVARCHAR(80)       NOT NULL,
    DuracionTurnoMin SMALLINT           NOT NULL CONSTRAINT DF_Profesionales_Duracion DEFAULT (30),
    Activo           BIT                NOT NULL CONSTRAINT DF_Profesionales_Activo DEFAULT (1),
    CONSTRAINT CK_Profesionales_Duracion CHECK (DuracionTurnoMin IN (15, 20, 30, 45, 60))
);
GO

CREATE TABLE dbo.Pacientes (
    Id       INT IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Pacientes PRIMARY KEY,
    Dni      VARCHAR(8)         NOT NULL,
    Nombre   NVARCHAR(120)      NOT NULL,
    Email    NVARCHAR(254)      NULL,
    CreadoEn DATETIME2(0)       NOT NULL CONSTRAINT DF_Pacientes_CreadoEn DEFAULT (SYSUTCDATETIME()),
    CONSTRAINT UQ_Pacientes_Dni UNIQUE (Dni),
    CONSTRAINT CK_Pacientes_Dni CHECK (LEN(Dni) BETWEEN 7 AND 8 AND Dni NOT LIKE '%[^0-9]%')
);
GO

CREATE TABLE dbo.Turnos (
    Id            INT IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Turnos PRIMARY KEY,
    ProfesionalId INT                NOT NULL CONSTRAINT FK_Turnos_Profesionales REFERENCES dbo.Profesionales (Id),
    PacienteId    INT                NOT NULL CONSTRAINT FK_Turnos_Pacientes REFERENCES dbo.Pacientes (Id),
    Inicio        DATETIME2(0)       NOT NULL,
    Fin           DATETIME2(0)       NOT NULL,
    Estado        VARCHAR(10)        NOT NULL CONSTRAINT DF_Turnos_Estado DEFAULT ('reservado'),
    CreadoEn      DATETIME2(0)       NOT NULL CONSTRAINT DF_Turnos_CreadoEn DEFAULT (SYSUTCDATETIME()),
    CanceladoEn   DATETIME2(0)       NULL,
    CONSTRAINT CK_Turnos_Rango CHECK (Fin > Inicio),
    CONSTRAINT CK_Turnos_Estado CHECK (Estado IN ('reservado', 'cancelado', 'atendido')),
    CONSTRAINT CK_Turnos_Cancelacion CHECK (
        (Estado = 'cancelado' AND CanceladoEn IS NOT NULL)
        OR (Estado <> 'cancelado' AND CanceladoEn IS NULL)
    )
);
GO

CREATE INDEX IX_Turnos_Profesional_Inicio ON dbo.Turnos (ProfesionalId, Inicio) INCLUDE (Fin, Estado);
CREATE INDEX IX_Turnos_Paciente_Inicio ON dbo.Turnos (PacienteId, Inicio) INCLUDE (Fin, Estado);
GO

-- Segunda red de seguridad: aunque el procedimiento fallara, la base no
-- acepta dos turnos activos del mismo profesional en el mismo horario.
CREATE UNIQUE INDEX UX_Turnos_Profesional_Inicio_Reservado
    ON dbo.Turnos (ProfesionalId, Inicio)
    WHERE Estado = 'reservado';
GO
