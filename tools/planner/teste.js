// Confere o motor com o que foi medido no jogo (oficina-medir.cs e oficina-ciclos.cs). Uso: node teste.js dados.json
const M = require('./motor.js'), D = JSON.parse(require('fs').readFileSync(process.argv[2])), C = new Map(D.crafts.map(c => [c.id, c]));
let ruim = 0; const ok = (n, a, b, tol) => { const v = Math.abs(a - b) <= tol; if (!v) ruim++; console.log(v ? 'ok  ' : 'ERRO', n, 'modelo', a, 'jogo', b); };
const P = M.doSave(D.montado);
ok('energia gasta', M.consumo(P), D.gasto, 0);
for (const [id, m, ent, s] of [['conv_iron_kit_1', 4, 2, 86], ['conv_wooden_kit_1', 5, 1, 146.3], ['conv_box_iron_ingot', 6, 2, 40], ['conv_glass', 4, 2, 40]]) ok('ciclo ' + id, M.ciclo(C.get(id), m, ent), s, 2);
const s = M.simular(P, C, 96); for (let i = 0; i < 3000; i++) s.segundo();
for (const [id, v] of [['conv_brick', 40], ['conv_stone_kit_1', 40], ['conv_building_kit_1', 80]]) {
  const b = s.bs.find(b => b.p.q === id), n = b.inicios.slice(-12); ok('oficina real ' + id, (n.at(-1) - n[0]) / (n.length - 1), v, 2);
}
console.log(s.bs.map(b => b.p.k + ' ' + b.p.q + ' ent ' + b.ent.length + ' sai ' + b.sai.length + ' ' + JSON.stringify(b.seg)).join('\n'));
process.exit(ruim ? 1 : 0);
