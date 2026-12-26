#!/usr/bin/env bash
# Load-test runner (F4-0252, docs/runbooks/carga.md). Local containers only; never CI, never staging or production.
#   run.sh subir                       build and start db, migrations and api (limited CPU and memory)
#   run.sh gerar pequeno|completo [AAAA-MM-DD]   volume data (houses, people, history) and its checks
#   run.sh verificar pequeno|completo [AAAA-MM-DD] [--reconstruir]   the checks again (with --reconstruir: the real rebuild of the read base)
#   run.sh cenario pico|fechamento|relatorio|importacao [--smoke]    one scenario with samples of backlog, errors and resources
#   run.sh cozinha [minutos]           a 3 h service of the kitchen (F4-0334) played in that many minutes (default 15); run gerar first
#   run.sh descer [--volumes]          stop this project (and drop its volume with --volumes)
set -euo pipefail

DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
RAIZ="$(cd "$DIR/../../.." && pwd)"
C=(docker compose -f "$DIR/compose.carga.yml")
PERFIL_ARQUIVO="$DIR/out/.perfil"

ate_padrao() { date -u -v-1d +%F 2>/dev/null || date -u -d 'yesterday' +%F; }

case "${1:-}" in
  subir)
    "${C[@]}" up -d --build db migrate api
    ;;
  gerar|verificar)
    comando="$1"; perfil="${2:?perfil: pequeno|completo}"; ate="${3:-$(ate_padrao)}"; extra="${4:-}"
    mkdir -p "$DIR/out"
    printf '%s %s\n' "$perfil" "$ate" > "$PERFIL_ARQUIVO"
    args=("$comando" --perfil "$perfil" --ate "$ate")
    if [ "$extra" = "--reconstruir" ]; then args+=(--reconstruir "http://api:8080"); fi
    "${C[@]}" --profile gerador run --rm -T --build gerador "${args[@]}"
    ;;
  cenario)
    cenario="${2:?cenario: pico|fechamento|relatorio|importacao}"; smoke=0; [ "${3:-}" = "--smoke" ] && smoke=1
    read -r perfil ate < "$PERFIL_ARQUIVO" || { echo "run gerar first"; exit 2; }
    carimbo="$(date -u +%Y%m%dT%H%M%SZ)"; run="${cenario}-${carimbo}$([ $smoke = 1 ] && echo -smoke)"; saida="$DIR/out/$run"; mkdir -p "$saida"
    API="$("${C[@]}" ps -q api)"; DB="$("${C[@]}" ps -q db)"
    {
      echo "commit: $(git -C "$RAIZ" rev-parse HEAD)$(git -C "$RAIZ" diff --quiet HEAD -- backend docker-compose.yml 2>/dev/null || echo ' (com alteracoes locais)')"
      echo "maquina: $(uname -sm); $(sysctl -n machdep.cpu.brand_string 2>/dev/null || grep -m1 'model name' /proc/cpuinfo || true); cpus=$(sysctl -n hw.ncpu 2>/dev/null || nproc); docker: $(docker info --format '{{.NCPU}} CPUs, {{.MemTotal}} bytes')"
      echo "limites: db 2 CPU/2 GB, api 2 CPU/1 GB, k6 2 CPU/1 GB (compose.carga.yml)"
      echo "carga no inicio: $(uptime)"
      echo "perfil: $perfil ate $ate; smoke=$smoke"
      echo "k6: $(grep -o 'grafana/k6@sha256:[0-9a-f]*' "$DIR/compose.carga.yml" | head -1)"
    } > "$saida/ambiente.txt"
    erros_antes="$(docker logs "$API" 2>&1 | grep -c '"LogLevel":"Error"' || true)"
    rm -f "$saida/parar"
    # outbox backlog sampler (before, during, after) and container resources
    "${C[@]}" --profile gerador run -d --rm -T -e "CARGA_OUT=/out/$run" gerador fila --perfil "$perfil" --ate "$ate" --intervalo 5 > "$saida/amostrador.id"
    ( while [ ! -f "$saida/parar" ]; do docker stats --no-stream --format '{"t":"'"$(date -u +%FT%TZ)"'","nome":"{{.Name}}","cpu":"{{.CPUPerc}}","mem":"{{.MemUsage}}"}' "$API" "$DB" >> "$saida/recursos.jsonl"; sleep 5; done ) &
    stats_pid=$!
    sleep 12
    k6() { # name script [-e VAR=val ...]
      local nome="$1" script="$2"; shift 2
      "${C[@]}" --profile k6 run --rm -T "$@" k6 run --summary-export "/out/$run/$nome.json" "/scripts/$script" > "$saida/$nome.log" 2>&1
    }
    envsmoke=(); [ $smoke = 1 ] && envsmoke=(-e SMOKE=1)
    pids=(); nomes=()
    lancar() { k6 "$@" & pids+=($!); nomes+=("$1"); }
    case "$cenario" in
      pico)
        lancar casa0 pico-do-salao.js "${envsmoke[@]}" -e CASA=0 -e "FASE_SEGUNDOS=${FASE_SEGUNDOS:-180}"
        lancar casa1 pico-do-salao.js "${envsmoke[@]}" -e CASA=1 -e VUS=6 -e "FASE_SEGUNDOS=${FASE_SEGUNDOS:-180}"
        lancar casa2 pico-do-salao.js "${envsmoke[@]}" -e CASA=2 -e VUS=3 -e "FASE_SEGUNDOS=${FASE_SEGUNDOS:-180}"
        ;;
      fechamento)
        lancar casa0 fechamento-do-turno.js "${envsmoke[@]}" -e CASA=0
        lancar casa1 pico-do-salao.js "${envsmoke[@]}" -e CASA=1 -e VUS=4 -e "FASE_SEGUNDOS=${FASE_SEGUNDOS:-180}"
        lancar casa2 pico-do-salao.js "${envsmoke[@]}" -e CASA=2 -e VUS=2 -e "FASE_SEGUNDOS=${FASE_SEGUNDOS:-180}"
        ;;
      relatorio)
        lancar casa0 pico-do-salao.js "${envsmoke[@]}" -e CASA=0 -e VUS=20 -e "FASE_SEGUNDOS=${FASE_SEGUNDOS:-180}"
        lancar dono relatorio-no-pico.js "${envsmoke[@]}" -e CASA=0 -e "DURACAO_SEGUNDOS=${DURACAO_SEGUNDOS:-540}"
        lancar casa1 relatorio-no-pico.js "${envsmoke[@]}" -e CASA=1 -e "DURACAO_SEGUNDOS=${DURACAO_SEGUNDOS:-540}"
        ;;
      importacao)
        lancar casa0 pico-do-salao.js "${envsmoke[@]}" -e CASA=0 -e VUS=10 -e "FASE_SEGUNDOS=${FASE_SEGUNDOS:-60}"
        lancar dono importacao-grande.js "${envsmoke[@]}" -e CASA=0
        ;;
      *) echo "unknown scenario $cenario"; exit 2 ;;
    esac
    falhou=0
    for i in "${!pids[@]}"; do wait "${pids[$i]}" || { echo "k6 ${nomes[$i]}: thresholds or errors failed (exit $?)"; falhou=1; }; done
    sleep 30   # let the outbox drain: the "after" of the backlog
    touch "$saida/parar"; wait "$stats_pid" 2>/dev/null || true
    docker wait "$(cat "$saida/amostrador.id")" >/dev/null 2>&1 || true
    erros_depois="$(docker logs "$API" 2>&1 | grep -c '"LogLevel":"Error"' || true)"
    echo "api_erros_no_log: $((erros_depois - erros_antes))" >> "$saida/ambiente.txt"
    python3 "$DIR/resumir.py" "$saida" > "$saida/resumo.md"
    cat "$saida/resumo.md"
    echo "saida: $saida"
    exit "$falhou"
    ;;
  cozinha)
    read -r perfil ate < "$PERFIL_ARQUIVO" || { echo "run gerar first"; exit 2; }
    "${C[@]}" --profile gerador run --rm -T --build gerador cozinha --perfil "$perfil" --ate "$ate" --api http://api:8080 --minutos "${2:-15}"
    ;;
  descer)
    "${C[@]}" --profile gerador --profile k6 down ${2:+-v}
    ;;
  *)
    sed -n 2,10p "${BASH_SOURCE[0]}"; exit 2 ;;
esac
