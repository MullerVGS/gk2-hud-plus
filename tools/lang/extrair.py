#!/usr/bin/env python3
"""Textos oficiais do jogo, em todos os idiomas, lidos dos arquivos dele (só leitura, sem abrir o jogo).

Cada idioma é um ScriptableObject `lng_<id>` em GraveyardKeeper2_Data/resources.assets. A classe LLBase serializa, nesta
ordem: aliases1, aliases2, id, txtIds, txts. Grava <saída>/<id>.json (chave → texto) e <saída>/_fontes.json: os caracteres da
fonte de cada idioma asiático, que só traz parte deles (o resto sai como quadrado vazio). Os textos são do jogo: a saída não
é versionada.

Uso: extrair.py <GraveyardKeeper2_Data> <pasta de saída>
"""
import json
import os
import re
import struct
import sys


class Reader:
    def __init__(self, data, pos):
        self.d, self.p = data, pos

    def int(self):
        v = struct.unpack_from("<i", self.d, self.p)[0]
        self.p += 4
        return v

    def str(self):
        n = self.int()
        if not 0 <= n < 1 << 20:
            raise ValueError("texto inválido")
        s = self.d[self.p:self.p + n].decode("utf-8")
        self.p += (n + 3) & ~3
        return s

    def list(self):
        n = self.int()
        if not 0 <= n < 1 << 17:
            raise ValueError("lista inválida")
        return [self.str() for _ in range(n)]


def font_tables(data):
    """Tabelas de caracteres das fontes TMP: registros de 16 bytes (tipo 1, unicode, glifo, escala 1.0)."""
    for m in re.finditer(rb"(?s)(?:\x01\x00\x00\x00.{3}\x00.{2}\x00\x00\x00\x00\x80\x3f){1000,}", data):
        yield {struct.unpack_from("<I", data, p + 4)[0] for p in range(m.start(), m.end(), 16)}


def main(data_dir, out):
    data = open(os.path.join(data_dir, "resources.assets"), "rb").read()
    os.makedirs(out, exist_ok=True)
    found = {}
    for m in re.finditer(rb"lng_[a-z][a-z_-]*", data):
        name = m.group().decode()
        if struct.unpack_from("<i", data, m.start() - 4)[0] != len(name):
            continue
        try:
            r = Reader(data, m.start() - 4)
            r.str()
            r.list(), r.list()
            lang, ids, txts = r.str(), r.list(), r.list()
        except (ValueError, UnicodeDecodeError, struct.error):
            continue
        if lang != name[4:] or len(ids) != len(txts) or not ids:
            continue
        found[lang] = dict(zip(ids, txts))
    if "en" not in found:
        sys.exit("extrair: nenhum idioma lido (o formato do jogo mudou?)")
    for lang, table in sorted(found.items()):
        json.dump(table, open(os.path.join(out, lang + ".json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)
        print(f"{lang}: {len(table)} textos, {len(set(found['en']) - set(table))} faltando em relação ao en")
    tables, fonts = list(font_tables(data)), {}
    for lang in ("ja", "ko", "zh_cn"):
        used = {ord(c) for v in found[lang].values() for c in re.sub(r"<[^>]+>|[\n\r\u200b]", "", v)}
        best = max(tables, key=lambda t: len(used & t), default=set())
        if len(used - best) > 5:
            sys.exit(f"extrair: não achei a fonte de {lang} (o formato do jogo mudou?)")
        fonts[lang] = "".join(map(chr, sorted(best)))
        print(f"fonte de {lang}: {len(best)} caracteres")
    json.dump(fonts, open(os.path.join(out, "_fontes.json"), "w", encoding="utf-8"), ensure_ascii=False)


if __name__ == "__main__":
    if len(sys.argv) != 3:
        sys.exit(__doc__)
    main(*sys.argv[1:])
