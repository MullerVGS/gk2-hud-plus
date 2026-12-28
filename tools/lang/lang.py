#!/usr/bin/env python3
"""Traduções dos mods (lang/<idioma>.json; o inglês é a fonte).

  lang.py check [idioma]            barreira: chaves, {0}, plurais, quebras, caracteres e traduções defasadas
  lang.py travar <idioma>           grava que as traduções do idioma valem para o inglês de agora (lang/_lock.json)
  lang.py folha <idioma>            folha de tradução: chave, inglês, pt-br, contexto e a tradução atual, em JSON
  lang.py termo <idioma> <regex>    como o jogo traduz: textos oficiais cujo inglês casa com a expressão
  lang.py oficial <idioma> <regex>  textos oficiais cuja tradução casa com a expressão

`termo` e `oficial` leem decomp/textos/ (tools/lang/extrair.py).
"""
import hashlib
import json
import os
import re
import sys

REPO = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..")
LANG = os.path.join(REPO, "lang")
TEXTS = os.path.join(REPO, "decomp", "textos")
GAME = ["de", "es", "fr", "ja", "ko", "pl", "pt-br", "ru", "tr", "zh_cn"]
FORMS = {"ru": ["one", "few", "many"], "pl": ["one", "few", "many"], "ja": ["other"], "ko": ["other"], "zh_cn": ["other"]}
SEGMENTED = {"zh_cn", "ja"}
MODS = ["GK2Hud", "GK2Map", "GK2Saves", "GK2ZombieRefund", "GK2Crafting", "GK2HudPlus", "Shared"]
GROUPS = {"CalendarL10n": "calendar", "QuestL10n": "quest", "HudL10n": "day"}
GROUP_BY_DIR = {"GK2Hud": "tooltip", "GK2Saves": "saves", "GK2ZombieRefund": "refund"}


def load(path):
    return json.load(open(path, encoding="utf-8"))


def table(lang):
    return load(os.path.join(LANG, lang + ".json"))


def forms(v):
    return v if isinstance(v, dict) else {"": v}


def digest(v):
    return hashlib.sha256(json.dumps(v, ensure_ascii=False, sort_keys=True).encode()).hexdigest()[:12]


def clean(s):
    return re.sub(r"</?nobr>|\u200b", "", s).replace("\\u00A0", "\u00a0")   # o jogo grava o espaço não separável por extenso


def native_chars(lang):
    path = os.path.join(TEXTS, lang + ".json")
    if not os.path.exists(path):
        return None
    return set("".join(clean(re.sub(r"<sprite[^>]*>", "", v)) for v in load(path).values()))


def font_chars(lang):
    path = os.path.join(TEXTS, "_fontes.json")
    return set(load(path).get(lang, "")) if os.path.exists(path) else None


def code_keys():
    """Chaves literais que o código pede; as montadas ("jk_" + tipo) ficam de fora."""
    out = {}
    for mod in MODS:
        for root, _, files in os.walk(os.path.join(REPO, mod)):
            if "/obj" in root or "/bin" in root:
                continue
            for f in files:
                if not f.endswith(".cs"):
                    continue
                text = open(os.path.join(root, f), encoding="utf-8").read()
                for m in re.finditer(r"\b(CalendarL10n|QuestL10n|L10n|Lang|Text)\.(?:T|N|TOrNull)\(([^;\n]*)", text):
                    cls, args = m.groups()
                    first = re.match(r'"([\w.-]+)"\s*[,)]', args)
                    cond = re.match(r'[^",()]+(?:\([^()]*\))?[^",()]*\? "([\w.]+)" : "([\w.]+)"\s*[,)]', args)
                    keys = [first.group(1)] if first else list(cond.groups()) if cond else []
                    if cls == "Text" and f != "ItemFinder.cs":
                        continue
                    group = GROUPS.get(cls) or ("picker" if cls == "Text" else GROUP_BY_DIR.get(mod) if cls == "L10n" else None)
                    for k in keys:
                        out[(group + "." if group else "") + k] = f
                for m in re.finditer(r'host\.(?:Feature|Option)\((?:\w+, )?"(\w+)"', text):
                    out[f"feature.{m[1]}.name"] = out[f"feature.{m[1]}.desc"] = f
    return out


def check(only=None):
    en, lock = table("en"), load(os.path.join(LANG, "_lock.json")) if os.path.exists(os.path.join(LANG, "_lock.json")) else {}
    fails, warns = [], []
    for k, f in sorted(code_keys().items()):
        if k not in en:
            fails.append(f"en: {f} pede a chave {k}, que não existe")
    for k in load(os.path.join(LANG, "_context.json")):
        if k != "_groups" and k not in en:
            fails.append(f"_context: {k} não existe no inglês")
    langs = [only] if only else sorted(f[:-5] for f in os.listdir(LANG) if f.endswith(".json") and f[0] != "_" and f != "en.json")
    for lang in langs:
        if lang not in GAME:
            fails.append(f"{lang}: o jogo não tem esse idioma")
            continue
        t, known, font = table(lang), native_chars(lang), font_chars(lang)
        for k in en:
            if k not in t:
                fails.append(f"{lang}: falta {k}")
        for k, v in t.items():
            if k not in en:
                fails.append(f"{lang}: {k} não existe no inglês")
                continue
            src = forms(en[k])
            want = set(re.findall(r"\{\d+\}", next(iter(src.values()))))
            if isinstance(en[k], dict):
                need = FORMS.get(lang, ["one", "other"])
                if not isinstance(v, dict) or sorted(v) != sorted(need):
                    fails.append(f"{lang}: {k} precisa das formas {', '.join(need)}")
                    continue
            elif isinstance(v, dict):
                fails.append(f"{lang}: {k} não tem plural no inglês")
                continue
            for form, s in forms(v).items():
                where = f"{lang}: {k}" + (f" ({form})" if form else "")
                if not s.strip() or s != s.strip():
                    fails.append(f"{where}: vazio ou com espaço sobrando")
                if set(re.findall(r"\{\d+\}", s)) != want or re.search(r"[{}]", re.sub(r"\{\d+\}", "", s)):
                    fails.append(f"{where}: marcadores diferentes do inglês ({', '.join(sorted(want)) or 'nenhum'}): {s}")
                if s.count("\n") != next(iter(src.values())).count("\n"):
                    fails.append(f"{where}: quebras de linha diferentes do inglês")
                if "|" in s and lang not in SEGMENTED:
                    fails.append(f"{where}: | só divide palavras em {', '.join(sorted(SEGMENTED))}")
                if re.search(r"\|\||^\||\|$|\|\n|\n\|", s):
                    fails.append(f"{where}: | sobrando")
                if lang in SEGMENTED and any(len(w) > 12 and re.search(r"[\u3040-\u9fff]{9}", w) for w in re.split(r"[|\n]", s)):
                    warns.append(f"{where}: trecho longo sem |, a linha não quebra ali: {s}")
                if re.search(r"[<>\u200b]", s):
                    fails.append(f"{where}: tag ou espaço invisível no texto")
                if font:
                    lost = sorted(set(s) - font - set("|\n"))
                    if lost:
                        fails.append(f"{where}: a fonte do jogo não tem {' '.join(lost)} (sai um quadrado vazio)")
                elif known:
                    odd = sorted(set(s) - known - set("|\n{}0123456789·~×"))
                    if odd:
                        warns.append(f"{where}: {' '.join(odd)} não aparece nos textos do jogo (a fonte tem?)")
        for k in en:
            if lang in lock and k in t and lock[lang].get(k) != digest(en[k]):
                fails.append(f"{lang}: {k} foi traduzido de um inglês antigo (revise e rode lang.py travar {lang})")
        if lang not in lock:
            fails.append(f"{lang}: sem trava (rode lang.py travar {lang} depois de revisar)")
    for w in warns:
        print("  ! ", w)
    for f in fails:
        print("  ✗ ", f)
    print("textos:", "FALHOU" if fails else "OK", f"({len(en)} chaves, {len(langs)} idioma(s), {len(fails)} falha(s), {len(warns)} aviso(s))")
    return 1 if fails else 0


def freeze(lang):
    path = os.path.join(LANG, "_lock.json")
    lock = load(path) if os.path.exists(path) else {}
    en = table("en")
    lock[lang] = {k: digest(en[k]) for k in table(lang) if k in en}
    json.dump(dict(sorted(lock.items())), open(path, "w", encoding="utf-8"), ensure_ascii=False, indent=1)
    print(f"{lang}: {len(lock[lang])} traduções travadas no inglês de agora")


def sheet(lang):
    en, pt, ctx = table("en"), table("pt-br"), load(os.path.join(LANG, "_context.json"))
    path = os.path.join(LANG, lang + ".json")
    cur = load(path) if os.path.exists(path) else {}
    rows = []
    for k, v in en.items():
        row = {"key": k, "en": v}
        if lang != "pt-br":
            row["pt-br"] = pt[k]
        if k in ctx:
            row["context"] = ctx[k]
        if k in cur:
            row["current"] = cur[k]
        rows.append(row)
    print(json.dumps({"groups": ctx["_groups"], "plural_forms": FORMS.get(lang, ["one", "other"]), "strings": rows}, ensure_ascii=False, indent=1))


def term(lang, rx, by_target=False, limit=40):
    en, t = load(os.path.join(TEXTS, "en.json")), load(os.path.join(TEXTS, lang + ".json"))
    hits = [k for k in en if re.search(rx, clean(t.get(k, "")) if by_target else en[k], re.I)]
    hits.sort(key=lambda k: len(en[k]))
    for k in hits[:limit]:
        print(f"{k}\n    en: {en[k]}\n    {lang}: {clean(t.get(k, ''))}")
    print(f"({len(hits)} textos" + (f", os {limit} mais curtos" if len(hits) > limit else "") + ")")


if __name__ == "__main__":
    a = sys.argv[1:]
    if a[:1] == ["check"] and len(a) <= 2:
        sys.exit(check(*a[1:]))
    elif a[:1] == ["travar"] and len(a) == 2:
        freeze(a[1])
    elif a[:1] == ["folha"] and len(a) == 2:
        sheet(a[1])
    elif a[:1] in (["termo"], ["oficial"]) and len(a) == 3:
        term(a[1], a[2], a[0] == "oficial")
    else:
        sys.exit(__doc__)
