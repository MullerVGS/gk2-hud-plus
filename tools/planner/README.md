# Planejador da oficina

Página com a cola de receitas, a calculadora e a planta simulada da oficina de esteiras. Os dados mostram só o que o save já liberou e não são versionados.

1. Green com o save carregado: `gk2 gatilhos` (dump do balanço) e `gk2 run docs/cenarios/oficina-exportar.cs`.
2. `python3 tools/planner/gerar.py <BepInEx/GK2Insight-dump> <saida>/dados.json <BepInEx/GK2Insight-dump>/icones.txt`
3. `gk2 run docs/cenarios/icones-exportar.cs` gera `icones.png` e `icones.json`; o azul puro do contorno vira quase preto.
4. `node tools/planner/teste.js <saida>/dados.json`: o motor contra os tempos medidos no jogo.
5. Publicar `index.html`, `estilo.css`, `motor.js`, `app.js` com os três arquivos gerados.

Regras medidas (1.014.5): zumbi dá um golpe a cada 10 s (`zombie_craft_sub_ticks_count`) e cada golpe faz floor(maestria/exigida) células, até 3; a esteira anda a cada 2 s com um item por casa; a bancada só recebe entre um lote e outro, uma unidade de cada ingrediente por passo e por entrada, e lê qualquer esteira que passe pela entrada. Provas: `oficina-medir.cs`, `oficina-ciclos.cs`, `oficina-licao.cs`.
