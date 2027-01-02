// Regras da oficina do Graveyard Keeper 2, medidas no jogo: encaixes das peças, ligações da esteira e simulação.
// Coordenadas em casas de esteira; y cresce para cima, como no jogo. Rotação: 0 desce, 1 esquerda, 2 sobe, 3 direita.
const Motor = (() => {
  const V = [[0, -1], [-1, 0], [0, 1], [1, 0]], op = r => (r + 2) % 4;
  const PASSO = 2, GOLPE = 10, TETO = 3, DIA = 450;
  const FAM = k => k.startsWith('conveyor_assemblybench_t') ? 'bancada' : k.startsWith('conveyor_furnace_t') ? 'forja' : k.startsWith('conveyor_kitchen_t') ? 'cozinha' : null;
  const FONTES = [['wood', 7], ['1h_stone', 3], ['sand', -1], ['clay', -5], ['coal', -9], ['iron_ore', -13], ['1h_marble', -17]];
  // [saída, entradas] por rotação, a partir do canto de baixo à esquerda
  const P3 = [[[-1, 1], [[3, 1], [3, 0]]], [[0, 2], [[0, -1], [2, -1]]], [[3, 1], [[-1, 1], [-1, 0]]], [[2, 2], [[0, -1], [2, -1]]]];
  const P2 = [[[-1, 1], [[2, 1], [2, 0]]], [[0, -1], [[0, 2], [1, 2]]], [[2, 1], [[-1, 1], [-1, 0]]], [[1, -1], [[1, 2], [0, 2]]]];
  const key = (x, y) => x + ',' + y;

  function forma(p) {
    const c = [], f = FAM(p.k), r = p.r || 0;
    if (f) {
      const n = f === 'cozinha' ? 2 : 3, g = (n === 2 ? P2 : P3)[r];
      for (let y = 0; y < n; y++) for (let x = 0; x < n; x++) c.push([p.x + x, p.y + y]);
      const abs = ([x, y]) => [p.x + x, p.y + y];
      return { n, cel: c, sai: abs(g[0]), ent: g[1].map(abs), auto: n === 3 && r % 2 ? [...abs(g[0]), 2] : null };
    }
    if (p.k === 'conveyor_cell_underground') {
      const at = i => [p.x + V[r][0] * i, p.y + V[r][1] * i];
      return { n: 1, cel: [0, 1, 3, 4].map(at), auto: [...at(4), r] };
    }
    return { n: 1, cel: [[p.x, p.y]] };
  }
  // Encaixes de extensão, para desenhar: pequeno (lateral) e grande (fundo)
  function encaixes(p) {
    const f = FAM(p.k), esp = p.r === 3;
    if (f === 'cozinha') return { kitchen_small: [[p.r === 0 || p.r === 3 ? 1 : 0, 1]], kitchen_big: [[p.r === 0 || p.r === 3 ? 0 : 1, 1]] };
    const esq = [[0, 0], [0, 1]], dir = [[2, 0], [2, 1]], g = esp ? [[0, 2], [1, 2]] : [[1, 2], [2, 2]];
    return f === 'forja' ? { furnace_small: esp ? dir : esq, furnace_big: g } : f === 'bancada' ? { assemblybench_small: esp ? esq : dir, assemblybench_big: g } : {};
  }

  function rede(pecas) {
    const nos = [], em = new Map();
    const novo = (t, x, y, r, p, mais) => { const n = { t, x, y, r, p, pais: [], filhos: [], item: null, ...mais }; nos.push(n); return n; };
    for (const p of pecas) {
      const f = forma(p), fam = FAM(p.k);
      if (fam) { novo('bancada', p.x, p.y, p.r, p, { f, ent: [], sai: [] }); }
      else {
        const t = { conveyor_cell: 'esteira', conveyor_splitter: 'divisor', conveyor_cell_underground: 'tunel', conveyor_cell_station: 'estacao', conveyor_chest_t1: 'bau', conveyor_chest_t2: 'bau' }[p.k];
        if (!t) continue;
        em.set(key(p.x, p.y), novo(t, p.x, p.y, p.r || 0, p, t === 'bau' ? { tem: new Map() } : {}));
      }
      if (f.auto) em.set(key(f.auto[0], f.auto[1]), novo('esteira', ...f.auto, p, { auto: 1 }));
    }
    const liga = (a, b) => { if (!a.filhos.includes(b)) { a.filhos.push(b); b.pais.push(a); } };
    const eixo = (s, d) => s.r % 2 ? d % 2 === 0 : d % 2 === 1;      // divisor: entra por um eixo, sai pelo outro
    function tenta(a, d) {
      const b = em.get(key(a.x + V[d][0] * (a.t === 'tunel' ? 4 : 1), a.y + V[d][1] * (a.t === 'tunel' ? 4 : 1)));
      if (!b) return;
      if (b.t === 'esteira' || b.t === 'tunel') { if (b.r !== op(d)) liga(a, b); }
      else if (b.t === 'bau') { if (a.t !== 'bau' && a.t !== 'tunel') liga(a, b); }
      else if (b.t === 'divisor') { if (eixo(b, d)) liga(a, b); }
      else if (b.t === 'estacao' && a.t !== 'bau' && b.r === op(d)) liga(a, b);
    }
    for (const a of [...nos]) {
      if (a.t === 'esteira' || a.t === 'tunel') tenta(a, a.r);
      else if (a.t === 'divisor') (a.r % 2 ? [1, 3] : [2, 0]).forEach(d => tenta(a, d));
      else if (a.t === 'bau') [0, 1, 2, 3].forEach(d => tenta(a, d));
      else if (a.t === 'bancada') {
        for (const [x, y] of a.f.ent) { const b = em.get(key(x, y)); if (b && (b.t === 'esteira' || b.t === 'divisor')) a.ent.push(b); }
        const b = em.get(key(...a.f.sai)); if (b && ['esteira', 'divisor', 'bau'].includes(b.t)) { a.sai.push(b); b.deBancada = a; }
      }
    }
    for (const [id, x] of FONTES) { const b = em.get(key(x, -19)); if (b && b.r !== 0 && (b.t === 'esteira' || b.t === 'tunel')) { const s = novo('fonte', x, -20, 2, null, { id, n: 0 }); liga(s, b); } }
    return { nos, em };
  }

  // Simula a oficina segundo a segundo, na mesma ordem do jogo.
  function simular(pecas, crafts, energia) {
    const g = rede(pecas), { nos } = g, gasto = consumo(pecas), liga = energia == null || energia >= gasto;
    const bs = nos.filter(n => n.t === 'bancada'), divs = nos.filter(n => n.t === 'divisor');
    for (const b of bs) {
      const c = crafts.get(b.p.q), m = b.p.m || 0;
      const ext = c && (!c.e || (b.p.e || []).includes(c.e));
      Object.assign(b, { c: c && ext && m >= c.m && m > 0 && c.s.includes(b.p.k) ? c : null, por: c ? Math.min(TETO, Math.floor(m / (c.m || 1))) : 0, tem: new Map(), est: 'espera', sub: 0, prog: 0, fila: [], feitos: 0, seg: { trabalha: 0, espera: 0, cheia: 0 }, inicios: [] });
    }
    let t = 0;
    const falta = (b, id) => { const n = b.c.in.find(i => i[0] === id); return n && (b.tem.get(id) || 0) < n[1]; };
    const pronto = b => b.c.in.every(([id, n]) => (b.tem.get(id) || 0) >= n);
    function solta(b) {
      for (const s of b.sai) {
        if (!b.fila.length) break;
        if (s.t === 'bau') { const i = b.fila.shift(); s.tem.set(i, (s.tem.get(i) || 0) + 1); s.entrou = (s.entrou || 0) + 1; conta(s, i); }
        else if (!s.item) { s.item = b.fila.shift(); s.de = b; }
      }
      if (!b.fila.length) { b.est = 'espera'; b.tem.clear(); b.prog = 0; }
    }
    const conta = (s, i) => { (s.rec ||= new Map()).set(i, (s.rec.get(i) || 0) + 1); };
    function dar(a, filho) {      // o que o pai entrega ao filho neste passo, ou null
      if (a.mexeu) return null;
      if (a.t === 'fonte') return a.id;
      if (a.t === 'bau') {
        const d = [0, 1, 2, 3].find(d => a.x + V[d][0] === filho.x && a.y + V[d][1] === filho.y), fil = a.p.f && a.p.f[d];
        const mao = a.p.s;       // abastecido à mão: nunca acaba
        if (fil) return a.tem.get(fil) || (mao && mao.includes(fil)) ? fil : null;
        for (const [i, n] of a.tem) if (n > 0) return i;
        return mao && mao.length ? mao[(a.vezMao = (a.vezMao || 0) + 1) % mao.length] : null;
      }
      if (a.t === 'divisor' && a.filhos.length === 2 && a.filhos[a.vez || 0] !== filho) return null;
      return a.item;
    }
    function puxa(n) {
      if (n.t === 'fonte' || n.t === 'bancada') return;
      if (n.t === 'bau') { for (const a of n.pais) { const i = (a.t === 'esteira' || a.t === 'divisor') && dar(a, n); if (i) { a.item = null; a.deu = 1; n.tem.set(i, (n.tem.get(i) || 0) + 1); conta(n, i); } } return; }
      if (n.item || n.mexeu) return;
      for (let k = 0; k < n.pais.length; k++) {
        const a = n.pais[(n.vezPai = ((n.vezPai ?? -1) + 1) % n.pais.length)], i = dar(a, n);
        if (!i) continue;
        if (a.t === 'bau') { if (a.tem.get(i) > 0) a.tem.set(i, a.tem.get(i) - 1); } else if (a.t === 'fonte') a.n++; else { a.item = null; a.deu = 1; }
        n.item = i; n.de = a; n.mexeu = 1; break;
      }
    }
    const fins = nos.filter(n => !n.filhos.length && n.t !== 'bancada');
    function passo() {
      for (const n of nos) { n.mexeu = 0; n.deu = 0; n.visto = 0; n.de = null; }
      for (const b of bs) if (b.c && b.est === 'espera') for (const e of b.ent) if (e.item && falta(b, e.item)) { b.tem.set(e.item, (b.tem.get(e.item) || 0) + 1); e.item = null; e.deu = 1; e.comeu = b; }
      const visita = n => { const pilha = [n]; while (pilha.length) { const a = pilha.pop(); if (a.visto) continue; a.visto = 1; puxa(a); for (const p of a.pais) if (!p.visto && (p.t !== 'divisor' || p.filhos.length < 2 || p.filhos[p.vez || 0] === a)) pilha.push(p); } };
      fins.forEach(visita); for (const n of nos) if (!n.visto && n.t !== 'bancada') visita(n);
      for (const n of nos) if (n.t === 'estacao' && n.item) { conta(n, n.item); n.saiu = n.item; n.item = null; }
      for (const b of bs) if (b.est === 'cheia') solta(b);
      for (const d of divs) if (d.filhos.length === 2 && (d.deu || (!d.mexeu && d.item))) d.vez = ((d.vez || 0) + 1) % 2;
    }
    function segundo() {
      t++;
      if (!liga) return false;
      for (const b of bs) {
        if (!b.c) continue;
        if (b.est === 'cheia') { b.seg.cheia++; continue; }
        b.seg[b.est]++;
        const golpe = ++b.sub >= GOLPE; if (golpe) b.sub = 0;
        if (b.est === 'espera') { if (pronto(b)) { b.est = 'trabalha'; b.inicios.push(t); } continue; }
        if (golpe && (b.prog += b.por) >= b.c.d) { b.feitos++; b.est = 'cheia'; for (const o of b.c.out) if (!o[3]) for (let i = 0; i < o[1]; i++) b.fila.push(o[0]); solta(b); }
      }
      if (t % PASSO) return false; passo(); return true;
    }
    return { ...g, bs, segundo, gasto, ligada: liga, get t() { return t; } };
  }

  const consumo = pecas => pecas.reduce((s, p) => { const f = forma(p); return s + (['conveyor_cell', 'conveyor_splitter', 'conveyor_cell_underground', 'conveyor_cell_station'].includes(p.k) ? 1 : 0) + (f.auto ? 1 : 0); }, 0);

  // Roda até estabilizar e mede alguns dias de jogo
  function medir(pecas, crafts, energia, aquece = 1800, mede = 4500) {
    const s = simular(pecas, crafts, energia); for (let i = 0; i < aquece; i++) s.segundo();
    for (const b of s.bs) { b.feitos = 0; b.seg = { trabalha: 0, espera: 0, cheia: 0 }; } for (const n of s.nos) { if (n.rec) n.rec.clear(); if (n.t === 'fonte') n.n = 0; }
    for (let i = 0; i < mede; i++) s.segundo();
    s.dias = mede / DIA; return s;
  }
  // Tempo médio de uma receita da oficina com zumbi, com a esteira entregando sem parar
  function ciclo(c, m, ent = 1) {
    const por = Math.min(TETO, Math.floor(m / (c.m || 1))); if (!por) return Infinity;
    const passos = Math.ceil(c.in.reduce((a, i) => a + i[1], 0) / ent), sai = Math.ceil(c.out.filter(o => !o[3]).reduce((a, o) => a + o[1], 0)) - 1;
    return GOLPE * (Math.ceil(c.d / por) + Math.floor((2 * passos - 1) / GOLPE)) + (sai > 0 ? 2 * sai - 1 : 0);
  }
  // Layout do save -> peças
  function doSave(montado) {
    const L = [];
    for (const b of montado) {
      const x = Math.round(b.x + (FAM(b.id) ? .13 : 0)), y = Math.floor(b.y);
      if (FAM(b.id)) L.push({ k: b.id, x: x + (FAM(b.id) === 'cozinha' ? 1 : 0), y: y + 1, r: b.r, q: b.q, m: b.m || 0, z: b.z, e: b.ext || [] });
      else if (/^conveyor_(cell|splitter|cell_underground|cell_station|chest_t\d)$/.test(b.id)) L.push({ k: b.id, x, y, r: b.r, ...(b.s ? { s: [...b.s] } : {}), ...(b.f ? { f: Object.fromEntries(Object.entries(b.f).map(([d, i]) => [['Down', 'Left', 'Up', 'Right'].indexOf(d), i])) } : {}) });
    }
    const autos = new Set(L.map(p => forma(p).auto).filter(Boolean).map(a => key(a[0], a[1])));
    const R = L.filter(p => p.k !== 'conveyor_cell' || !autos.has(key(p.x, p.y)));
    const g = rede(R); for (const n of g.nos) if (n.t === 'bau' && n.p.s && (n.pais.length || n.deBancada || !n.filhos.length)) delete n.p.s;
    return R;
  }
  return { V, op, PASSO, GOLPE, TETO, DIA, FAM, FONTES, key, forma, encaixes, rede, simular, medir, ciclo, consumo, doSave };
})();
if (typeof module !== 'undefined') module.exports = Motor;
