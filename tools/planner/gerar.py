#!/usr/bin/env python3
"""Dados do planejador: junta o dump do GK2 Insight, a medição da oficina (docs/cenarios/oficina-exportar.cs) e os textos do
jogo, e deixa só o que o save já liberou. Uso: gerar.py <pasta do dump> <saida.json> <icones.txt>"""
import json, math, re, sys, collections, pathlib

dump, saida, icones = pathlib.Path(sys.argv[1]), pathlib.Path(sys.argv[2]), pathlib.Path(sys.argv[3])
raiz = pathlib.Path(__file__).resolve().parents[2]
def L(n):
    d = json.loads((dump / f"{n}.json").read_text()); return d if isinstance(d, list) else list(d.values())
def T(l):
    d = json.loads((raiz / f"decomp/textos/{l}.json").read_text()); return d.get("texts", d)
pt, en = T("pt-br"), T("en")
ofi = json.loads((dump / "oficina.json").read_text()); K = ofi["knowledge"]
W = {x["id"]: x for x in L("wgoDefs")}; I = {x["id"]: x for x in L("itemDefs")}; B = L("buildingDefs"); P = {x["id"]: x for x in L("perkDefs")}
pres, ub, uc = set(ofi["present"]), set(K["unlockedBuildings"]), set(K["unlockedCrafts"])
limpa = lambda s: re.sub(r"<[^>]+>|\u200b", "", s or "").strip()
def nome(i, d=None):
    a = limpa(pt.get(i)) or limpa((d or {}).get("_name")); b = limpa(en.get(i)) or limpa((d or {}).get("_name")); return [a or b or i, b or a or i]
porIngles = {}
for k, v in en.items():
    if k in pt: porIngles.setdefault(limpa(v).lower(), limpa(pt[k]))
def nome2(i, d=None):
    """Nome com as voltas que o jogo dá: id, id com _, base:1, e por último o mesmo texto inglês em outra chave."""
    b = i.split(":")[0]
    for k in (i, b, i.replace(":", "_"), b + ":1"):
        if limpa(pt.get(k)): return [limpa(pt[k]), limpa(en.get(k)) or limpa(pt[k])]
    e = limpa((d or {}).get("_name")); return [porIngles.get(e.lower(), e) or i, e or i]
ex = lambda x: (x or {}).get("expressionStringUnparsed") or ""

def qtd(s):
    """'12+4*#perk_x' -> (12, 4, 'perk_x')"""
    s = s.replace(" ", "")
    m = re.fullmatch(r"([\d.]+)(?:\+(?:([\d.]+)\*)?[#$](z?perk_\w+))?", s)
    if not m: return None
    return float(m[1]), float(m[2] or 1) if m[3] else 0, m[3]

erguer = collections.defaultdict(list)
for b in B:
    if "Place" in b["buildingMode"]:
        for w in {b["wgoId"], re.sub("_place$", "", b["wgoId"])}: erguer[w].append(b)
conhece = lambda s: s in pres or any(not b["isNeedsUnlock"] or b["id"] in ub for b in erguer.get(s, []))
FORA = re.compile(r"^(test_|repair_sign|t_b_|bridge_|conveyor_place_pins|basement_|rest_bench|conveyor_woodworkbench|zombie_fishing_spot)")

crafts, estacoes, itens, tot = [], {}, {}, collections.Counter()
grupos = collections.defaultdict(list)
for x in I.values():
    for g in set(re.findall(r'"(gr_\w+)"', json.dumps(x))): grupos[g].append(x["id"])
def item(i):
    if i not in itens:
        d = I.get(i, {}); ic = d.get("iconId") or i; base, _, star = i.partition(":"); n = nome2(i, d)
        if i.startswith("gr_") and grupos[i]:
            m = [x for x in grupos[i] if not x.startswith("bag_")][0]; v = list(dict.fromkeys(tuple(nome2(x, I.get(x))) for x in grupos[i] if not x.startswith("bag_"))); n = [v[0][0] + " (qualquer)", v[0][1] + " (any)"] if len(v) == 1 or len(v) > 3 else [" ou ".join(x[0] for x in v), " or ".join(x[1] for x in v)]; ic = I[m].get("iconId") or m
        elif star.isdigit(): n = [a + " " + "★" * int(star) for a in n]
        itens[i] = {"n": n, "i": ic}
    return i
for c in L("craftDefs"):
    st = [s for s in c.get("craftsIn", []) if not FORA.match(s)]
    if c["isHidden"] or not st or c["autopsyTypeCraft"] != "None" or c.get("isAutopsyCraft"): continue
    if (c["isNeedsUnlock"] and c["id"] not in uc) or not any(conhece(s) for s in st): tot["bloqueadas"] += 1; continue
    ins = []
    for n in c.get("needItems", []):
        q = qtd(ex(n["count"])); ins.append([item(n.get("id") or ""), q[0] if q else 1])
    outs = []
    for o in (c.get("outputItems") or {}).get("chanceOutputItems", []):
        if not o.get("id"): continue
        q = qtd(ex(o["count"])); ch = ex(o.get("chance")); r = [item(o["id"]), q[0] if q else 1]
        r.append([q[1], q[2]] if q and q[1] else 0); r.append(ch if ch and ch != "1" else 0)
        if not q: tot["qtd não lida " + ex(o["count"])] += 1
        outs.append(r)
    if not outs: tot["sem saída"] += 1; continue
    if any(itens[x[0]]["n"][0] == x[0] for x in ins + outs): tot["sem nome no jogo"] += 1; continue
    for s in st:
        if conhece(s) and s not in estacoes:
            w = W[s]; estacoes[s] = {"n": nome2(s, w), "t": (w.get("talent") or "").replace("talent_", ""), "auto": ex(w.get("autocraftTickDuration")), "i": w.get("craftIconId") or "", "tem": s in pres}
    crafts.append({"id": c["id"], "s": [s for s in st if conhece(s)], "d": float(ex(c["duration"]) or 0), "m": c.get("talentLock") or 0, "auto": c["isAuto"], "e": c.get("extensionNeedId") or 0, "in": ins, "out": outs, "star": c["isStarCraft"]})
usados = {x[0] for c in crafts for x in c["in"] + c["out"]}; itens = {k: v for k, v in itens.items() if k in usados}
ext = {}
for c in crafts:
    if c["e"] and c["e"] not in ext: ext[c["e"]] = {"n": nome(c["e"], W.get(c["e"])), "tem": c["e"] in pres, "ok": conhece(c["e"])}
perks = {p: nome(p, P.get(p)) for c in crafts for o in c["out"] if o[2] for p in [o[2][1]]}

# Oficina: peças construíveis e liberadas
obras = {}
for b in B:
    if "Place" not in b["buildingMode"] or "builder_conveyor" not in b.get("buildsIn", []) or b["id"] not in ub: continue
    w = re.sub("_place$", "", b["wgoId"])
    obras[w] = {"n": nome(w, W.get(w)), "c": [[item(n["id"]), float(ex(n["count"]))] for n in b.get("needItems", [])], "i": W.get(w, {}).get("craftIconId") or "", "slot": b.get("customBuildAreaId") if b["chooseCustomBuildAreaType"] == "FullCoverSoft" else 0, "inv": W.get(w, {}).get("inventorySize")}

X, Y = ofi["buildPos"]; cel = collections.defaultdict(list)
for i, j, ids, bloq, fixo in ofi["grid"]: cel[(math.floor((i + 1) / 2), math.floor(j / 2))].append(("conveyor_place" in ids.split(",")) and not bloq)
chao = sorted([x, y] for (x, y), v in cel.items() if len(v) == 4 and all(v))
montado = []
for b in ofi["built"]:
    x, y = (b["p"][0] - X) / .64, (b["p"][1] - Y) / .6
    montado.append({k: v for k, v in {"id": b["id"], "x": round(x, 2), "y": round(y, 2), "r": b["rot"], "q": (b.get("queue") or [None])[0], "z": b.get("zombie"), "f": b.get("slots") or None, "s": (b.get("inv") or None) if "chest" in b["id"] else None, "m": max((b.get("mastery") or {"": 0}).values()) or None, "ext": [next(o["id"] for o in ofi["built"] if o["g"] == g) for g in b.get("ext", [])] or None}.items() if v is not None})
pecas = {k: v for k, v in ofi["parts"].items() if k in obras and isinstance(v, dict)}
dados = {"versao": ofi["version"], "dia": ofi["day"], "energia": ofi["power"]["ConveyorPowerSource"], "gasto": ofi["power"]["ConveyorCells"], "bloqueadas": tot["bloqueadas"], "crafts": crafts, "estacoes": estacoes, "ext": ext, "perks": perks, "itens": itens, "obras": obras, "chao": chao, "montado": montado}
J = lambda v: json.dumps(v, ensure_ascii=False, separators=(",", ":"))
def linhas(v): return "[\n" + ",\n".join(map(J, v)) + "\n]" if isinstance(v, list) else "{\n" + ",\n".join(J(k) + ":" + J(x) for k, x in v.items()) + "\n}"
saida.write_text("{\n" + ",\n".join(J(k) + ":" + (linhas(v) if k in ("crafts", "itens", "estacoes", "obras", "montado") else J(v)) for k, v in dados.items()) + "\n}\n")
icones.write_text("\n".join(sorted({v["i"] for v in itens.values()} | {v["i"] for v in estacoes.values()} | {v["i"] for v in obras.values()} - {""})))
print(len(crafts), "receitas", len(itens), "itens", len(estacoes), "estações", len(obras), "obras", len(chao), "chão", dict(tot), saida.stat().st_size // 1024, "KB")
