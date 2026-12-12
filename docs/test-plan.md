# Test plan

## Scope

In scope: the HTTP API (`src/Turnos.Api`) and the database logic behind it (tables, constraints, `ReservarTurno`, `CancelarTurno`, `HorariosLibres`).

Out of scope: authentication (the API has none), capacity planning for production hardware, and any UI. Performance is covered only as a regression check: a short load test with fixed thresholds on CI runners.

## Approach

| Level | Tool | Where | Runs in CI |
| --- | --- | --- | --- |
| Unit, C# | xUnit | `tests/Turnos.Tests/Unitarios` | yes |
| Unit, database | tSQLt | `db/tests` | yes |
| Integration | xUnit + Testcontainers + WebApplicationFactory | `tests/Turnos.Tests/Integracion` | yes |
| API, black box | Postman + Newman | `postman/` | yes |
| Load | k6 | `perf/carga.js` | yes |

Test data: the migrations seed four professionals (30, 20 and 45 minute slots, plus one inactive). Postman creates its own patients with random DNIs and books on a random future weekday, so runs don't collide. tSQLt fakes every table it touches. Integration tests use a fresh container per run and a clock the test controls.

Entry criteria: the stack starts with `docker compose up` and `/salud` answers 200.
Exit criteria: every automated test passes in CI, and no open bug of severity high or above.

## Cases

Technique key: **BV** boundary values, **EP** equivalence partitioning, **ST** state transition, **CC** concurrency, **CT** contract, **LD** load.

### Patients

| ID | Case | Technique | Expected | Automated in |
| --- | --- | --- | --- | --- |
| P-01 | Register with valid DNI, name and email | EP | 201, `Location` header, name and email normalized | Postman |
| P-02 | DNI with 7 and 8 digits | BV | accepted | xUnit |
| P-03 | DNI with 6 and 9 digits, dots, letters, leading space | BV, EP | 400 on `dni` | xUnit, Postman |
| P-04 | Same DNI twice | EP | 409 `DNI_DUPLICADO` | Postman, integration |
| P-05 | Name missing, blank, one letter, 120 and 121 characters | BV | 400 on `nombre` except 120 | xUnit, Postman |
| P-06 | Malformed email | EP | 400 on `email` | xUnit, Postman |
| P-07 | Malformed JSON body | EP | 400 | Postman |
| P-08 | Look up by id and by DNI, existing and not | EP | 200 / 404 `PACIENTE_INEXISTENTE` | Postman |

### Booking

| ID | Case | Technique | Expected | Automated in |
| --- | --- | --- | --- | --- |
| T-01 | Book a free slot | EP | 201, end = start + slot length, slot leaves the free list | tSQLt, Postman, integration |
| T-02 | Start exactly at "now" | BV | 422 `TURNO_EN_EL_PASADO` | tSQLt |
| T-03 | Start in the past (by the office clock) | EP | 422 `TURNO_EN_EL_PASADO` | Postman, integration |
| T-04 | Saturday | EP | 422 `FUERA_DE_HORARIO` | tSQLt, Postman |
| T-05 | 07:30 | BV | 422 `FUERA_DE_HORARIO` | tSQLt, Postman |
| T-06 | Last slot, ending exactly at 20:00 | BV | 201 | tSQLt |
| T-07 | Starting at 20:00 | BV | 422 `FUERA_DE_HORARIO` | tSQLt, Postman |
| T-08 | Off the professional's grid (08:30 on a 20 minute grid) | EP | 422 `FUERA_DE_GRILLA` | tSQLt, Postman |
| T-09 | Inactive or missing professional | EP | 422 `PROFESIONAL_NO_DISPONIBLE` | tSQLt, Postman |
| T-10 | Missing patient | EP | 422 `PACIENTE_INEXISTENTE` | tSQLt, Postman |
| T-11 | Same slot, same professional | EP | 409 `PROFESIONAL_OCUPADO` | Postman |
| T-12 | Partial overlap with an appointment from an older grid | BV | 409 `PROFESIONAL_OCUPADO` | tSQLt |
| T-13 | Patient overlapping with another professional (10:00-10:30 and 10:20-10:40) | BV | 409 `PACIENTE_OCUPADO` | tSQLt, integration |
| T-14 | Back to back appointments (10:00-10:30, then 10:30) | BV | both 201 | integration |
| T-15 | A cancelled appointment doesn't block its slot | ST | 201 | tSQLt, Postman, integration |
| T-16 | 20 simultaneous requests for the same slot | CC | exactly one 201, nineteen 409 | integration |
| T-17 | A failed booking leaves no rows behind | EP | table unchanged | tSQLt |
| T-18 | Server with `SET DATEFIRST 7` | EP | Monday still a working day | tSQLt |
| T-19 | Timestamp sent in UTC (`Z`) | EP | 400 on `inicio` | xUnit, Postman |
| T-20 | Timestamp with seconds | EP | 400 on `inicio` | xUnit |
| T-21 | Empty body | EP | 400 on the three fields | Postman |

### Cancelling

| ID | Case | Technique | Expected | Automated in |
| --- | --- | --- | --- | --- |
| C-01 | 121 and 120 minutes before | BV | 200, status `cancelado`, `canceladoEn` set | tSQLt, integration |
| C-02 | 119 minutes before | BV | 422 `CANCELACION_TARDIA` | tSQLt, integration |
| C-03 | Cancel twice | ST | 409 `TURNO_NO_CANCELABLE` | tSQLt, Postman |
| C-04 | Cancel an attended appointment | ST | 409 `TURNO_NO_CANCELABLE` | tSQLt |
| C-05 | Cancel a missing appointment | EP | 404 `TURNO_INEXISTENTE` | tSQLt, Postman |

State transitions for an appointment:

```mermaid
stateDiagram-v2
    [*] --> reservado: ReservarTurno
    reservado --> cancelado: CancelarTurno (2 h or more ahead)
    reservado --> atendido
    cancelado --> [*]
    atendido --> [*]
```

### Free slots and contract

| ID | Case | Technique | Expected | Automated in |
| --- | --- | --- | --- | --- |
| H-01 | Empty day: 16 slots of 45 minutes, 48 of 15 | BV | full grid, first 08:00, last ends 20:00 | tSQLt |
| H-02 | One booking removes its slot and any it overlaps | EP | 14 of 16 left | tSQLt |
| H-03 | Weekend or inactive professional | EP | empty list | tSQLt |
| H-04 | Missing `fecha` | EP | 400 | Postman |
| K-01 | `/profesionales` matches its JSON Schema, no extra fields | CT | pass | Postman |
| K-02 | Every error is `application/problem+json` with `codigo` | CT | pass | Postman |
| K-03 | No response is a 5xx | CT | pass | Postman (collection level) |

### Load

All four run together in one k6 run of about 90 seconds; each is a threshold, so a miss fails CI.

| ID | Case | Technique | Expected | Automated in |
| --- | --- | --- | --- | --- |
| L-01 | 20 reads per second (professionals, free slots) | LD | p95 under 300 ms | k6 |
| L-02 | 10 concurrent users booking random free slots over ten days | LD, CC | p95 under 800 ms, at least 200 bookings, only 200/201/409 | k6 |
| L-03 | 30 patients book the same slot at the same instant, in the middle of L-01 and L-02 | CC | exactly one 201, the rest 409 `PROFESIONAL_OCUPADO` | k6 |
| L-04 | After the run, every agenda the test touched | CC | no two reserved appointments overlap; one appointment in the stampede slot | k6 (teardown) |

## Findings

### BUG-01: malformed JSON returns 500

| | |
| --- | --- |
| Severity | Medium |
| Found by | Postman, "03 Pacientes / JSON mal formado" (K-03 and P-07) |
| Steps | `POST /pacientes` with body `{"dni": "30111222", "nombre": ` |
| Expected | 400 Bad Request |
| Actual | 500 Internal Server Error, logged as an unhandled exception |
| Cause | Minimal APIs raise `BadHttpRequestException` with status 400, but `UseExceptionHandler()` maps every exception to 500. |
| Fix | `ExceptionHandlerOptions.StatusCodeSelector` returns the exception's own status for `BadHttpRequestException`. |
| Regression test | P-07 stays in the collection. |

New bugs go through the [bug report template](../.github/ISSUE_TEMPLATE/bug.yml).
