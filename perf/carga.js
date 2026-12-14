// Prueba de carga con k6. Tres escenarios a la vez contra la API levantada
// con docker compose:
//
//   consultas    lecturas a ritmo constante (listar profesionales, horarios libres)
//   reservas     usuarios que reservan turnos libres al azar, cada vez más
//   mismo_turno  una estampida: 30 pacientes piden el mismo turno en el mismo instante
//
// Lo que se mide no es solo velocidad. Bajo carga la API tiene que seguir
// cumpliendo las reglas: nunca dos turnos superpuestos, nunca un 500, y en la
// estampida exactamente un ganador. El teardown revisa las agendas al final.
//
//   k6 run perf/carga.js
//   BASE_URL=http://otro-host:8080 k6 run perf/carga.js
import http from 'k6/http'
import { check, fail, sleep } from 'k6'
import { Counter } from 'k6/metrics'
import exec from 'k6/execution'

const BASE_URL = __ENV.BASE_URL || 'http://localhost:8080'
const DURACION = __ENV.DURACION || '1m'
const PACIENTES = 120
const ESTAMPIDA = 30
const DIAS = 10

const reservasOk = new Counter('reservas_ok')
const reservasRechazadas = new Counter('reservas_rechazadas')
const respuestasInesperadas = new Counter('respuestas_inesperadas')
const ganadoresEstampida = new Counter('ganadores_estampida')

// 409 es una respuesta correcta cuando dos personas compiten por un turno.
http.setResponseCallback(http.expectedStatuses(200, 201, 409))

export const options = {
  scenarios: {
    consultas: {
      executor: 'constant-arrival-rate',
      exec: 'consultas',
      rate: 20,
      timeUnit: '1s',
      duration: DURACION,
      preAllocatedVUs: 10,
      maxVUs: 40,
    },
    reservas: {
      executor: 'ramping-vus',
      exec: 'reservas',
      startVUs: 1,
      stages: [
        { duration: '20s', target: 10 },
        { duration: DURACION, target: 10 },
        { duration: '10s', target: 0 },
      ],
    },
    mismo_turno: {
      executor: 'per-vu-iterations',
      exec: 'mismoTurno',
      vus: ESTAMPIDA,
      iterations: 1,
      startTime: '30s',
    },
  },
  thresholds: {
    // Errores de verdad: 5xx, timeouts, cualquier estado fuera de 200/201/409.
    http_req_failed: ['rate<0.01'],
    respuestas_inesperadas: ['count==0'],
    'http_req_duration{escenario:consultas}': ['p(95)<300'],
    'http_req_duration{escenario:reservas}': ['p(95)<800'],
    ganadores_estampida: ['count==1'],
    reservas_ok: ['count>=200'],
    'checks{tipo:integridad}': ['rate==1'],
  },
}

// Un día hábil al azar entre 60 y 400 días adelante, para poder correr la
// prueba muchas veces contra la misma base sin chocar con corridas viejas.
function diaHabilFuturo() {
  const d = new Date()
  d.setUTCDate(d.getUTCDate() + 60 + Math.floor(Math.random() * 340))
  while ([0, 6].includes(d.getUTCDay())) d.setUTCDate(d.getUTCDate() + 1)
  return d.toISOString().slice(0, 10)
}

function json(res) {
  try {
    return res.json()
  } catch {
    return null
  }
}

export function setup() {
  const res = http.get(`${BASE_URL}/profesionales`)
  if (res.status !== 200) fail(`la API no responde en ${BASE_URL}: ${res.status}`)
  const profesionales = res.json().filter((p) => p.activo).map((p) => p.id)

  const base = 10_000_000 + Math.floor(Math.random() * 80_000_000)
  const pacientes = []
  for (let i = 0; i < PACIENTES + ESTAMPIDA; i++) {
    const r = http.post(
      `${BASE_URL}/pacientes`,
      JSON.stringify({ dni: String(base + i), nombre: `Paciente de carga ${i}` }),
      { headers: { 'Content-Type': 'application/json' } },
    )
    if (r.status !== 201) fail(`no se pudo crear el paciente ${i}: ${r.status} ${r.body}`)
    pacientes.push(r.json().id)
  }

  // Diez días para la carga general (uno solo se llena en segundos) y otro
  // aparte para la estampida.
  const dias = new Set()
  while (dias.size < DIAS + 1) dias.add(diaHabilFuturo())
  const [fechaEstampida, ...fechas] = [...dias]

  const libres = json(http.get(`${BASE_URL}/profesionales/${profesionales[0]}/horarios-libres?fecha=${fechaEstampida}`))
  if (!libres || libres.length === 0) fail('no hay horarios libres para la estampida')

  return {
    profesionales,
    pacientes: pacientes.slice(0, PACIENTES),
    pacientesEstampida: pacientes.slice(PACIENTES),
    fechas,
    estampida: { profesionalId: profesionales[0], fecha: fechaEstampida, inicio: libres[0].inicio },
  }
}

const azar = (xs) => xs[Math.floor(Math.random() * xs.length)]
const jsonHeaders = (escenario) => ({ headers: { 'Content-Type': 'application/json' }, tags: { escenario } })

export function consultas(data) {
  const tags = { tags: { escenario: 'consultas' } }
  if (Math.random() < 0.3) {
    const r = http.get(`${BASE_URL}/profesionales`, tags)
    check(r, { 'profesionales: 200': (x) => x.status === 200 }) || respuestasInesperadas.add(1)
    return
  }
  const id = azar(data.profesionales)
  const r = http.get(`${BASE_URL}/profesionales/${id}/horarios-libres?fecha=${azar(data.fechas)}`, tags)
  check(r, { 'horarios libres: 200': (x) => x.status === 200 }) || respuestasInesperadas.add(1)
}

// Cada usuario mira la agenda, elige un horario, lo pide y se toma un
// segundo antes de volver a empezar, como haría una persona apurada.
export function reservas(data) {
  const profesionalId = azar(data.profesionales)
  const libres = json(
    http.get(`${BASE_URL}/profesionales/${profesionalId}/horarios-libres?fecha=${azar(data.fechas)}`, {
      tags: { escenario: 'reservas' },
    }),
  )
  sleep(0.5)
  if (!libres || libres.length === 0) return // ese día está lleno

  const r = http.post(
    `${BASE_URL}/turnos`,
    JSON.stringify({ profesionalId, pacienteId: azar(data.pacientes), inicio: azar(libres).inicio }),
    jsonHeaders('reservas'),
  )
  if (r.status === 201) {
    reservasOk.add(1)
  } else if (r.status === 409 && ['PROFESIONAL_OCUPADO', 'PACIENTE_OCUPADO'].includes(json(r)?.codigo)) {
    // Alguien ganó el turno entre la consulta y la reserva, o el paciente
    // ya tiene otro a esa hora. Es lo esperado con varios usuarios.
    reservasRechazadas.add(1)
  } else {
    respuestasInesperadas.add(1)
    console.error(`reserva: ${r.status} ${r.body}`)
  }
  sleep(0.5)
}

export function mismoTurno(data) {
  const { profesionalId, inicio } = data.estampida
  const pacienteId = data.pacientesEstampida[exec.vu.idInTest - 1] ?? azar(data.pacientesEstampida)
  const r = http.post(`${BASE_URL}/turnos`, JSON.stringify({ profesionalId, pacienteId, inicio }), jsonHeaders('mismo_turno'))
  if (r.status === 201) ganadoresEstampida.add(1)
  else if (!(r.status === 409 && json(r)?.codigo === 'PROFESIONAL_OCUPADO')) {
    respuestasInesperadas.add(1)
    console.error(`estampida: ${r.status} ${r.body}`)
  }
}

// Revisa las agendas que tocó la prueba: ningún par de turnos reservados
// puede superponerse, y la estampida dejó un solo turno en su horario.
export function teardown(data) {
  const tags = { tags: { tipo: 'integridad' } }
  for (const id of data.profesionales) {
    let superpuestos = 0
    for (const fecha of data.fechas) {
      const turnos = json(http.get(`${BASE_URL}/turnos?profesionalId=${id}&fecha=${fecha}`)) || []
      const activos = turnos.filter((t) => t.estado === 'reservado').sort((a, b) => a.inicio.localeCompare(b.inicio))
      superpuestos += activos.filter((t, i) => i > 0 && t.inicio < activos[i - 1].fin).length
    }
    check(superpuestos, { [`profesional ${id}: sin turnos superpuestos`]: (n) => n === 0 }, tags.tags)
  }
  const { profesionalId, fecha, inicio } = data.estampida
  const enEseHorario = (json(http.get(`${BASE_URL}/turnos?profesionalId=${profesionalId}&fecha=${fecha}`)) || []).filter(
    (t) => t.inicio === inicio && t.estado === 'reservado',
  )
  check(enEseHorario, { 'estampida: un solo turno en el horario': (t) => t.length === 1 }, tags.tags)
}
