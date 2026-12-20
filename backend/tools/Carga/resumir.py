#!/usr/bin/env python3
"""Turns the files of one load run (k6 summaries, outbox backlog samples, container samples, environment) into the markdown of the report (docs/runbooks/carga.md, "Modelo do relatorio").
usage: resumir.py <run-dir>      A run whose folder name ends in -smoke is labelled SMOKE: its numbers are never official."""
import json, os, re, sys, glob

run = sys.argv[1]
nome = os.path.basename(run.rstrip("/"))
smoke = nome.endswith("-smoke")


def ler(caminho):
    with open(caminho, encoding="utf-8") as f:
        return f.read()


def jsonl(caminho):
    if not os.path.exists(caminho):
        return []
    return [json.loads(l) for l in ler(caminho).splitlines() if l.strip()]


print(f"# Relatorio de carga: {nome}")
print()
print("> **SMOKE: numeros de fumaca para provar o roteiro, NAO sao a medicao oficial.**" if smoke else "> Medicao.")
print()
print("## Maquina, commit e volume")
print("```")
print(ler(os.path.join(run, "ambiente.txt")).strip())
volume = os.path.join(os.path.dirname(run.rstrip("/")), "carga-volume.json")
if os.path.exists(volume):
    v = json.loads(ler(volume))
    print(f"volume: perfil {v['perfil']}, semente {v['semente']}, gerador v{v['versaoDoGerador']}, {v['dias']} dias ate {v['ultimoDia']}")
    for c in v["casas"]:
        print(f"  {c['nome']}: {c['comandas']} comandas ({c['fechadas']} fechadas, {c['canceladas']} canceladas), {c['itens']} itens, {c['pagamentos']} pagamentos, {c['eventos']} eventos, maior dia {c['maximoNoDia']}, ticket medio R$ {c['ticketMedioCentavos'] / 100:.2f}")
print("```")
print()

metas = {"lancar-item": 300, "abrir-comanda": 500, "pagar": 500, "fechar-comanda": 500, "fechar-caixa": 500, "conta": 1500, "relatorio-do-dia": 3000, "relatorio-longo": 10000, "importacao-previa": 10000, "importacao-aplicar": 10000}
provisorias = {"importacao-previa", "importacao-aplicar", "fechar-comanda", "fechar-caixa"}
print("## p95 contra as metas (RNF2)")
print()
print("| processo | operacao | fase | amostras | p50 ms | p95 ms | p99 ms | meta ms | resultado |")
print("|---|---|---|---|---|---|---|---|---|")
erros_http = []
for arq in sorted(glob.glob(os.path.join(run, "*.json"))):
    nome_k6 = os.path.basename(arq)[:-5]
    if nome_k6 in ("resumo",):
        continue
    try:
        dados = json.loads(ler(arq))
    except json.JSONDecodeError:
        continue
    m = dados.get("metrics", {})
    for chave, val in sorted(m.items()):
        r = re.match(r"http_req_duration\{operacao:([^,]+),fase:([^}]+)\}", chave)
        if not r:
            continue
        op, fase = r.groups()
        meta = metas.get(op)
        p95 = val.get("p(95)")
        amostras = val.get("count", "")
        if p95 is None or (p95 == 0 and val.get('med', 0) == 0):
            continue
        if fase == "estresse":
            resultado = "informativo (estresse)"
        elif meta is None:
            resultado = "-"
        else:
            resultado = ("passou" if p95 < meta else "NAO ATINGIU") + (" (meta provisoria)" if op in provisorias else "")
        print(f"| {nome_k6} | {op} | {fase} | {amostras} | {val.get('med', val.get('p(50)', 0)):.0f} | {p95:.0f} | {val.get('p(99)', 0):.0f} | {meta if meta else '-'} | {resultado} |")
    falhas = m.get("http_req_failed", {})
    checks = m.get("checks", {})
    reqs = m.get("http_reqs", {})
    erros_http.append((nome_k6, falhas.get("value", falhas.get("rate")), checks.get("value", checks.get("rate")), reqs.get("count"), reqs.get("rate")))
print()
print("## Erros e taxa de requisicoes")
print()
print("| processo | taxa de falha HTTP | taxa de checks ok | requisicoes | req/s |")
print("|---|---|---|---|---|")
for n, f, c, q, r in erros_http:
    print(f"| {n} | {f if f is not None else '-'} | {c if c is not None else '-'} | {q if q is not None else '-'} | {f'{r:.1f}' if r is not None else '-'} |")
print()
amb = ler(os.path.join(run, "ambiente.txt"))
m = re.search(r"api_erros_no_log: (\d+)", amb)
print(f"Erros no log da API durante a execucao: {m.group(1) if m else '?'}")
print()

print("## Fila do outbox (eventos pendentes)")
print()
fila = jsonl(os.path.join(run, "fila.jsonl"))
if fila:
    print("| casa | antes | maximo durante | depois (final) | mais antigo no pico (s) |")
    print("|---|---|---|---|---|")
    for casa in sorted({f["casa"] for f in fila}):
        amostras = [f for f in fila if f["casa"] == casa]
        print(f"| {casa} | {amostras[0]['pendentes']} | {max(a['pendentes'] for a in amostras)} | {amostras[-1]['pendentes']} | {max(a['maisAntigoSegundos'] for a in amostras)} |")
    print()
    print(f"{len(fila)} amostras a cada 5 s. Criterio: sem crescimento da fila (o valor final volta ao inicial).")
else:
    print("(sem amostras)")
print()

print("## Recursos dos containers (amostras de `docker stats`)")
print()
rec = jsonl(os.path.join(run, "recursos.jsonl"))
if rec:
    por = {}
    for r in rec:
        d = por.setdefault(r["nome"], {"cpu": 0.0, "mem": 0.0})
        d["cpu"] = max(d["cpu"], float(r["cpu"].rstrip("%") or 0))
        usado = r["mem"].split("/")[0].strip()
        mm = re.match(r"([\d.]+)\s*([KMG]i?B)", usado)
        if mm:
            fator = {"KiB": 1 / 1024, "MiB": 1, "GiB": 1024, "KB": 1 / 1024, "MB": 1, "GB": 1024}[mm.group(2)]
            d["mem"] = max(d["mem"], float(mm.group(1)) * fator)
    print("| container | CPU maximo (% de 1 nucleo) | memoria maxima (MiB) |")
    print("|---|---|---|")
    for n, d in por.items():
        print(f"| {n} | {d['cpu']:.0f} | {d['mem']:.0f} |")
else:
    print("(sem amostras)")
print()
print("## Veredito")
print()
print("Preencher na medicao oficial: meta atingida ou ticket aberto com a causa (docs/runbooks/carga.md)." if not smoke else "SMOKE: nao ha veredito; os numeros acima so provam que o roteiro roda.")
