# turnos-qa

A small appointment booking API for a medical office, built on SQL Server, and the test suite around it. The API is the excuse; the point of the repo is the testing: Postman collections that run in CI with Newman, unit tests for the stored procedures written in tSQLt, integration tests against a real SQL Server started by Testcontainers, and a written test plan that ties them together.

[![CI](https://github.com/Sanntinat/turnos-qa/actions/workflows/ci.yml/badge.svg)](https://github.com/Sanntinat/turnos-qa/actions/workflows/ci.yml)
![.NET](https://img.shields.io/badge/.NET_10-512BD4?style=flat-square&logo=dotnet&logoColor=white)
![SQL Server](https://img.shields.io/badge/SQL_Server_2022-CC2927?style=flat-square&logo=microsoftsqlserver&logoColor=white)
![Postman](https://img.shields.io/badge/Postman-FF6C37?style=flat-square&logo=postman&logoColor=white)
![k6](https://img.shields.io/badge/k6-7D64FF?style=flat-square&logo=k6&logoColor=white)
![Docker](https://img.shields.io/badge/Docker_Compose-2496ED?style=flat-square&logo=docker&logoColor=white)
[![License](https://img.shields.io/badge/License-MIT-blue?style=flat-square)](LICENSE)

`C#` `ASP.NET Core` `SQL Server 2022` `T-SQL` `tSQLt` `Postman` `Newman` `k6` `xUnit` `Testcontainers` `Dapper` `DbUp` `Docker` `GitHub Actions`

## Why I built it

I wanted a project where the tests are the thing worth reading. Booking appointments sounds trivial until you write down the rules: no double booking, not even when two people click at the same moment; no appointments on weekends or after closing time; each professional works on their own grid of 20, 30 or 45 minute slots; cancellations need two hours' notice. Every one of those rules has edges, and edges are where bugs live.

The business rules live in the database, in stored procedures, which is how a lot of companies that run on SQL Server still work. That makes the database worth testing on its own, not only through the API.

The API and the data speak Spanish, because it models a medical office in Argentina.

## What the API does

| Method | Route | What it does |
| --- | --- | --- |
| `GET` | `/salud` | API and database health check |
| `GET` | `/profesionales` | List professionals, with their slot length |
| `GET` | `/profesionales/{id}/horarios-libres?fecha=` | Free slots for a professional on a given day |
| `POST` | `/pacientes` | Register a patient (DNI, name, optional email) |
| `GET` | `/pacientes/{id}` and `/pacientes?dni=` | Look up a patient |
| `POST` | `/turnos` | Book an appointment |
| `GET` | `/turnos/{id}` and `/turnos?profesionalId=&fecha=` | One appointment, or a professional's day |
| `POST` | `/turnos/{id}/cancelacion` | Cancel an appointment |

Errors come back as `application/problem+json` with a stable `codigo` field (`PROFESIONAL_OCUPADO`, `FUERA_DE_HORARIO`, `CANCELACION_TARDIA` and so on), so tests check the reason for a rejection and not just the status code. The OpenAPI document is at `/openapi/v1.json` and imports straight into Postman.

### The rules

- Monday to Friday, from 08:00 to 20:00. An appointment that would end after 20:00 is rejected.
- Each professional has a slot length (15, 20, 30, 45 or 60 minutes) and a grid that starts at 08:00. With 20 minute slots, 08:20 is valid and 08:30 is not.
- A professional can't have two appointments that overlap, and neither can a patient, even with two different professionals.
- No bookings in the past. "Now" is the office's local time (Argentina), and times are sent without a time zone; a UTC timestamp is rejected instead of being silently converted.
- Cancelling takes at least two hours' notice. Exactly two hours is fine.
- A cancelled appointment frees its slot.

## How it's tested

```mermaid
flowchart TB
    subgraph CI[GitHub Actions, on every push and pull request]
        direction TB
        unit[xUnit<br/>validation rules] --> integ
        integ[xUnit + Testcontainers<br/>API in memory against a real SQL Server]
        newman[Newman<br/>Postman collection against the API in Docker]
        tsqlt[tSQLt<br/>stored procedures and functions, in isolation]
        k6[k6<br/>load test with thresholds]
    end
    integ --> sql[(SQL Server 2022)]
    newman --> api[API container] --> sql
    k6 --> api
    tsqlt --> sql
```

Each layer checks something the others can't see well:

- **tSQLt** (`db/tests/`, 25 tests). Unit tests for `ReservarTurno`, `CancelarTurno` and `HorariosLibres`. `tSQLt.FakeTable` swaps each table for an empty copy without constraints, so a test sets up exactly the rows it needs, including rows the real constraints wouldn't allow, like an old appointment on a grid that no longer exists. Each test runs inside a transaction that is rolled back. Some favorites: the boundary at exactly 20:00, a failed booking that must leave nothing half-written, and a test that switches `SET DATEFIRST` to make sure "Monday" doesn't depend on the server's language.
- **Postman** (`postman/`, 35 requests, 110 assertions). The black box view: contract checks with JSON Schema, every error code, and a full story that chains requests (look up free slots, book a random one, check it disappeared, try to double book it, cancel, check it's back, let someone else take it). The collection picks a random future weekday and random DNIs, so it can run again and again against the same database.
- **Integration** (`tests/Turnos.Tests/Integracion`). The API runs in memory against a throwaway SQL Server container, with a clock the tests control. This is where the concurrency test lives: 20 patients try to book the same slot at the same time, and exactly one must win. It also covers the two-hour cancellation boundary by moving the clock to 121, 120 and 119 minutes before the appointment.
- **Unit** (`tests/Turnos.Tests/Unitarios`). Input validation: DNI formats, name length limits, email, UTC timestamps.
- **Load** (`perf/carga.js`, k6). Three scenarios at once against the API in Docker: 20 reads per second, 10 people booking random free slots over ten days, and halfway through, 30 patients asking for the same slot in the same instant. Speed is only part of it. The run fails if the 95th percentile goes over 300 ms for reads or 800 ms for bookings, if anything answers outside 200, 201 and 409, if the stampede has anything other than exactly one winner, or if the agendas end up with two overlapping appointments. On my machine a one minute run books about 650 appointments with a p95 around 4 ms.

The [test plan](docs/test-plan.md) lists every case with the technique behind it (boundary values, equivalence classes, state transitions) and where it's automated.

![Newman HTML report: 35 requests, 110 assertions, none failed](docs/images/newman-report.png)

Every CI run saves this HTML report from Newman as an artifact, with each request, its response and its assertions, along with the tSQLt results in JUnit, the .NET tests in TRX with coverage, and the k6 summary.

### A bug the suite found

The first run of the Postman collection failed on "JSON mal formado": sending a broken JSON body returned **500** instead of 400. ASP.NET Core raises a `BadHttpRequestException` that already carries a 400, but the global exception handler was turning every exception into a 500. The fix is a status code selector in `Program.cs`, and the request stays in the collection as a regression test. The write-up is in the [test plan](docs/test-plan.md#findings).

## Run it

You need Docker. For the .NET tests, also the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```bash
docker compose up -d --build --wait
curl http://localhost:8080/salud
```

The API creates the database and applies the migrations in `db/migraciones/` when it starts, and loads four professionals so you can book right away.

### Postman

Import `postman/turnos-qa.postman_collection.json` and `postman/local.postman_environment.json` into Postman and run the collection in order. Or from the terminal:

```bash
npx newman run postman/turnos-qa.postman_collection.json -e postman/local.postman_environment.json
```

### tSQLt

```bash
./scripts/tsqlt.sh
```

The script downloads tSQLt, enables CLR on the server, installs the framework in the `Turnos` database, loads `db/tests/` and runs everything. Results end up in `resultados/tsqlt.xml` as JUnit.

### k6

```bash
k6 run perf/carga.js                 # one minute; DURACION=5m for longer
BASE_URL=http://otro-host:8080 k6 run perf/carga.js
```

You need [k6](https://grafana.com/docs/k6/latest/set-up/install-k6/). It creates its own patients and books on random weekdays 60 to 400 days ahead, so it can run against the same database as Postman.

### .NET tests

```bash
dotnet test
```

The integration tests start their own SQL Server container, so they don't need the compose stack.

## Project layout

```
db/migraciones/    schema, stored procedures and seed data (applied by DbUp, in order)
db/tests/          tSQLt test classes
src/Turnos.Api/    ASP.NET Core minimal API (Dapper, no ORM)
tests/Turnos.Tests unit and integration tests (xUnit, Testcontainers)
postman/           collection and environment
perf/carga.js      k6 load test and its thresholds
scripts/tsqlt.sh   installs tSQLt and runs the database tests
docs/test-plan.md  scope, cases, techniques and findings
```

## A few decisions

- **Rules in stored procedures, with `@Ahora` as a parameter.** The procedure never reads the clock, so tSQLt tests can pin "now" to any moment.
- **Two locks against double booking.** `ReservarTurno` reads with `UPDLOCK, HOLDLOCK`, which serializes bookings for the same professional. A filtered unique index on `(ProfesionalId, Inicio) WHERE Estado = 'reservado'` is the safety net if anything ever gets past it.
- **Savepoints instead of `XACT_ABORT`.** The procedures roll back to a savepoint when called inside an outer transaction. That's what lets tSQLt, which wraps every test in a transaction, test the error paths.
- **Weekday math without `DATEPART`.** `DATEDIFF(DAY, '19000101', @fecha) % 7` gives 0 for Monday on any server, whatever `DATEFIRST` or language it's set to.
- **Local time, no time zone.** People think of appointments in local time, and Argentina has no daylight saving. Sending a UTC timestamp is an error, not a guess.

## License

[MIT](LICENSE)
