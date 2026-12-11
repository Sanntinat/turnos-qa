#!/usr/bin/env bash
# Instala tSQLt en la base Turnos (si hace falta), carga los tests de
# db/tests y los corre. Deja el resultado en JUnit en resultados/tsqlt.xml.
# Necesita el compose levantado: la API crea la base al arrancar.
set -euo pipefail
cd "$(dirname "$0")/.."

SA_PASSWORD="${SA_PASSWORD:-Turnos_Dev_2026!}"
TSQLT_DIR="${TSQLT_DIR:-.tsqlt}"

sqlcmd() {
  docker compose exec -T sqlserver /opt/mssql-tools18/bin/sqlcmd \
    -C -I -b -S localhost -U sa -P "$SA_PASSWORD" "$@"
}

buscar() { find "$TSQLT_DIR" -type f -name "$1" | head -n 1; }

if [ -z "$(buscar tSQLt.class.sql 2>/dev/null)" ]; then
  echo "Descargando tSQLt..."
  mkdir -p "$TSQLT_DIR"
  curl -fsSL -o "$TSQLT_DIR/tsqlt.zip" https://tsqlt.org/download/tsqlt/
  # El zip oficial usa barras invertidas en las rutas: unzip avisa y sale
  # con código 1 (advertencia), pero extrae bien. Desde 2 es error de verdad.
  unzip -o -q "$TSQLT_DIR/tsqlt.zip" -d "$TSQLT_DIR" || [ $? -eq 1 ]
fi

PREPARE_SERVER=$(buscar PrepareServer.sql)
TSQLT_CLASS=$(buscar tSQLt.class.sql)
if [ -z "$PREPARE_SERVER" ] || [ -z "$TSQLT_CLASS" ]; then
  echo "No se encontraron PrepareServer.sql y tSQLt.class.sql en $TSQLT_DIR" >&2
  exit 1
fi

instalado=$(sqlcmd -d Turnos -h -1 -W -Q "SET NOCOUNT ON; SELECT CASE WHEN SCHEMA_ID('tSQLt') IS NULL THEN 0 ELSE 1 END" | tr -d '[:space:]')
if [ "$instalado" != "1" ]; then
  echo "Preparando el servidor (CLR) e instalando tSQLt..."
  sqlcmd -d master < "$PREPARE_SERVER" > /dev/null
  sqlcmd -d Turnos < "$TSQLT_CLASS" > /dev/null
fi

echo "Cargando tests..."
for archivo in db/tests/*.sql; do
  sqlcmd -d Turnos < "$archivo" > /dev/null
done

mkdir -p resultados
estado=0
sqlcmd -d Turnos -Q "EXEC tSQLt.RunAll" || estado=$?
sqlcmd -d Turnos -y 0 -Q "SET NOCOUNT ON; EXEC tSQLt.XmlResultFormatter" | sed -n "/^</,\$p" > resultados/tsqlt.xml
exit "$estado"
