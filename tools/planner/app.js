(async () => {
const $ = i => document.getElementById(i), esc = s => String(s ?? '').replace(/[&<>"']/g, c => '&#' + c.charCodeAt(0) + ';');
const [D, IC] = await Promise.all(['dados.json', 'icones.json'].map(f => fetch(f).then(r => r.json())));
const C = new Map(D.crafts.map(c => [c.id, c])), M = Motor, FL = v => (+v).toLocaleString('pt-BR', { maximumFractionDigits: v < 10 ? 1 : 0 });
const atlas = new Image(); atlas.src = 'icones.png'; await atlas.decode().catch(() => {});
const nI = i => D.itens[i]?.n[0] || i, nE = i => (D.ext[i] || D.obras[i])?.n[0] || i, nK = k => D.obras[k]?.n[0] || D.estacoes[k]?.n[0] || k;
const curto = s => s.replace(/^(Banco de Montagem|Cozinha): /, '');
const ic = i => { const n = IC[i]; return n == null ? '<i class="ic sem"></i>' : `<i class="ic" style="--x:${n % 24};--y:${n / 24 | 0}"></i>`; }, icI = i => ic(D.itens[i]?.i);
const tempo = s => s === Infinity ? 'nunca' : s < 60 ? Math.round(s) + ' s' : (s / 60 | 0) + ' min' + (s % 60 >= 1 ? ' ' + Math.round(s % 60) + ' s' : '');
const norm = s => s.normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase();
const BANC = k => !!M.FAM(k), CORT = { red: 'vermelho', green: 'verde', blue: 'azul', orange: 'laranja', yellow: 'amarelo' };
const limpo = o => JSON.parse(JSON.stringify(o)), calmo = matchMedia('(prefers-reduced-motion:reduce)').matches;

/* ---------- blueprints ---------- */
const SAVE = { id: 'save', nome: `Minha oficina hoje (dia ${D.dia})`, pecas: M.doSave(D.montado), energia: D.energia };
let bps = new Map([['save', SAVE]]), atual = limpo(SAVE), sel = new Set(), desf = [], refaz = [], sim, med, problemas = [], tocando = !calmo;
let db = null, lido = false, sujo = false, gravando = false, tSalva = 0;
const LS = { le: () => { try { return JSON.parse(localStorage.getItem('gk2-planos') || '[]'); } catch { return []; } }, grava: () => { try { localStorage.setItem('gk2-planos', JSON.stringify([...bps.values()].filter(b => b.id !== 'save'))); } catch {} } };
for (const b of LS.le()) bps.set(b.id, b);
const status = t => { $('salvo').textContent = t; };
function salvar() {
  if (atual.id === 'save') return;
  bps.set(atual.id, limpo({ ...atual, ts: Date.now() })); LS.grava(); sujo = true; clearTimeout(tSalva); status('Salvando…'); tSalva = setTimeout(grava, 900);
}
async function grava() {
  if (!db || !lido) { status('Guardado só neste navegador'); return; }
  if (gravando) { tSalva = setTimeout(grava, 500); return; }
  gravando = true; sujo = false; const b = bps.get(atual.id);
  try { if (b) await db.doc('blueprints/' + b.id).set(limpo({ nome: b.nome, pecas: b.pecas, energia: b.energia, ts: b.ts })); if (!sujo) status('Salvo'); }
  catch { sujo = true; status('Não salvou na nuvem; guardado neste navegador'); }
  gravando = false;
}
function bifurca() {       // o retrato do save não muda: a primeira edição cria uma cópia
  if (atual.id !== 'save') return;
  let n = 1; while ([...bps.values()].some(b => b.nome === 'Blueprint ' + n)) n++;
  atual = { ...atual, id: crypto.randomUUID(), nome: 'Blueprint ' + n }; bps.set(atual.id, limpo(atual)); listaBps();
}
function listaBps() { $('bp').innerHTML = [...bps.values()].map(b => `<option value="${esc(b.id)}"${b.id === atual.id ? ' selected' : ''}>${esc(b.nome)}</option>`).join(''); $('bExcluir').disabled = $('bNome').disabled = atual.id === 'save'; }
function abre(b) { atual = limpo(b); sel.clear(); desf = []; refaz = []; listaBps(); muda(0); status(b.id === 'save' ? 'Editar cria uma cópia' : ''); }
function antes() { bifurca(); desf.push(JSON.stringify(atual.pecas)); if (desf.length > 120) desf.shift(); refaz = []; }
function volta(a, b) { if (!a.length) return; b.push(JSON.stringify(atual.pecas)); atual.pecas = JSON.parse(a.pop()); sel.clear(); muda(); }
let tMed = 0;
function muda(grv = 1) { sim = M.simular(atual.pecas, C, atual.energia); clearTimeout(tMed); tMed = setTimeout(analisa, 160); if (grv) salvar(); $('bDesfaz').disabled = !desf.length; $('bRefaz').disabled = !refaz.length; }
function novo(nome, pecas, energia = D.energia) { const b = { id: crypto.randomUUID(), nome, pecas, energia }; bps.set(b.id, b); abre(b); salvar(); listaBps(); }

/* ---------- análise ---------- */
const soma = (m, i, n) => m.set(i, (m.get(i) || 0) + n);
function analisa() {
  med = M.medir(atual.pecas, C, atual.energia); problemas = [];
  const add = (t, p, g = 2) => problemas.push({ t, p, g });
  if (med.gasto > atual.energia) add(`Energia insuficiente: a linha gasta ${med.gasto} e você tem ${atual.energia}. Com falta, tudo para, não só uma parte.`, null);
  for (const b of med.bs) {
    const p = b.p, c = C.get(p.q), n = nK(p.k);
    if (!c) { add(`${n}: escolha uma receita.`, p, 1); continue; }
    if (c.e && !(p.e || []).includes(c.e)) { add(`${n}: falta ${curto(nE(c.e))}. Sem essa extensão a receita não existe na bancada.`, p); continue; }
    if (!p.m) { add(`${n}: sem zumbi. Informe a maestria de quem vai trabalhar aqui.`, p); continue; }
    if (p.m < c.m) { add(`${n}: a receita pede maestria ${c.m} e o zumbi tem ${p.m}. Ele nem começa.`, p); continue; }
    if (!b.ent.length) { add(`${n}: nenhuma esteira passa pelas entradas (setas amarelas).`, p); continue; }
    if (!b.sai.length) { add(`${n}: nada recebe a saída. A bancada enche e para.`, p); continue; }
    if (!med.ligada) continue;
    const tot = b.seg.trabalha + b.seg.espera + b.seg.cheia, f = c.in.filter(([i, q]) => (b.tem.get(i) || 0) < q).map(i => nI(i[0]));
    const preso = b.ent.find(e => e.item && !e.filhos.length && !(c.in.some(i => i[0] === e.item && (b.tem.get(e.item) || 0) < i[1])));
    if (!b.feitos) {
      if (b.est === 'cheia') add(`${n}: a saída está entupida. O que vem depois não dá conta ou não tem para onde ir.`, p);
      else if (preso) add(`${n}: entrada entupida por ${nI(preso.item)}, que ela não precisa agora. Faça a esteira passar pela entrada e acabar em um baú, ou use a segunda entrada.`, p);
      else add(`${n}: não chega ${f.join(' nem ') || 'ingrediente'}.`, p);
    } else if (b.seg.cheia / tot > .15) add(`${n}: passa ${Math.round(b.seg.cheia / tot * 100)}% do tempo com a saída cheia. O gargalo está depois dela.`, p, 1);
    else if (b.seg.espera / tot > .25) add(`${n}: passa ${Math.round(b.seg.espera / tot * 100)}% do tempo esperando ingrediente. O gargalo está antes dela.`, p, 1);
  }
  painel();
}
const custoDe = ps => { const m = new Map(); for (const p of ps) { for (const [i, n] of D.obras[p.k]?.c || []) soma(m, i, n); for (const e of p.e || []) for (const [i, n] of D.obras[e]?.c || []) soma(m, i, n); } return m; };
const sig = p => [p.k, p.x, p.y, p.r].join();
const linI = (i, v) => `<div class="li mini">${icI(i)}<span>${esc(nI(i))}</span><b>${v}</b></div>`;
function painel() {
  const el = $('painel'), um = sel.size === 1 && atual.pecas.find(p => sel.has(p));
  if (document.activeElement && el.contains(document.activeElement) && document.activeElement.matches('input')) return painelNumeros(um);
  if (um) return painelPeca(um);
  const pr = new Map(), cons = new Map();
  if (med) { for (const b of med.bs) if (b.feitos) { for (const o of b.c.out) if (!o[3]) soma(pr, o[0], b.feitos * o[1]); for (const i of b.c.in) soma(pr, i[0], -b.feitos * i[1]); } for (const n of med.nos) if (n.t === 'fonte' && n.n) soma(cons, n.id, n.n); }
  const ja = new Set(SAVE.pecas.map(sig)), novas = custoDe(atual.pecas.filter(p => !ja.has(sig(p)))), exj = new Map(SAVE.pecas.map(p => [sig(p), p.e || []]));
  for (const p of atual.pecas) if (ja.has(sig(p))) for (const e of p.e || []) if (!exj.get(sig(p)).includes(e)) for (const [i, n] of D.obras[e]?.c || []) soma(novas, i, n);
  const sai = [...pr].filter(([i, n]) => n > 0.5 * med.dias && med.bs.some(b => b.feitos && b.c.out.some(o => o[0] === i))), g = med?.gasto || 0;
  el.innerHTML = `${sel.size > 1 ? `<section><h3>${sel.size} peças selecionadas</h3><div class="linha"><button data-a="copiar">Duplicar</button><button data-a="apagar">Apagar</button></div></section>` : ''}
  <section><h3>${problemas.length ? 'O que corrigir' : 'Linha em ordem'}</h3>${problemas.sort((a, b) => b.g - a.g).slice(0, 8).map(q => `<button class="aviso${q.g < 2 ? ' leve' : ''}" data-i="${q.p ? atual.pecas.indexOf(q.p) : -1}">${esc(q.t)}</button>`).join('') || (med?.bs.length ? '<div class="aviso bom">Todas as bancadas recebem, trabalham e escoam.</div>' : '<p class="pq">Comece por uma bancada da lista à esquerda e leve uma esteira até ela.</p>')}</section>
  <section><h3>Sobra por dia do jogo</h3>${sai.map(([i, n]) => linI(i, FL(n / med.dias))).join('') || '<p class="pq">Nada ainda.</p>'}</section>
  <section><h3>Gasta dos contêineres por dia</h3>${[...cons].map(([i, n]) => linI(i, FL(n / med.dias))).join('') || '<p class="pq">Nada.</p>'}</section>
  <section><h3>Energia: ${g} de ${atual.energia}</h3><div class="med"><i class="${g > atual.energia ? 'c' : 'w'}" style="width:${Math.min(100, g / Math.max(1, atual.energia) * 100)}%"></i></div><div class="campo"><label>Energia disponível<input id="pEner" type="number" min="0" value="${atual.energia}"></label></div></section>
  <section><h3>Material para construir o que mudou</h3>${[...novas].sort((a, b) => b[1] - a[1]).map(([i, n]) => linI(i, n)).join('') || '<p class="pq">Nada além do que já está montado no seu save.</p>'}</section>`;
}
function estat(p) {
  const b = med?.bs.find(b => b.p === p); if (!b || !b.c) return '';
  const t = (b.seg.trabalha + b.seg.espera + b.seg.cheia) || 1, pc = k => b.seg[k] / t * 100;
  const prox = b.por < 3 ? (b.por + 1) * b.c.m : 0;
  return `<div class="med"><i class="w" style="width:${pc('trabalha')}%"></i><i class="e" style="width:${pc('espera')}%"></i><i class="c" style="width:${pc('cheia')}%"></i></div><p class="pq">Trabalha ${Math.round(pc('trabalha'))}%, espera ingrediente ${Math.round(pc('espera'))}%, saída cheia ${Math.round(pc('cheia'))}%.</p>
  ${b.c.out.filter(o => !o[3]).map(o => linI(o[0], FL(b.feitos * o[1] / med.dias) + ' por dia')).join('')}
  <p>Faz ${b.por} ${b.por > 1 ? 'células' : 'célula'} por golpe: ${tempo(Math.ceil(b.c.d / b.por) * 10)} de trabalho por lote. ${prox ? `Com maestria ${prox} faria ${b.por + 1}.` : 'É o máximo por golpe.'}</p>`;
}
function painelNumeros(p) { const e = $('pEst'); if (e && p) e.innerHTML = problemas.filter(q => q.p === p).map(q => `<div class="aviso">${esc(q.t)}</div>`).join('') + estat(p); }
function painelPeca(p) {
  let h = `<section><div class="tit">${BANC(p.k) ? ic(D.estacoes[p.k]?.i) : ''}<h2>${esc(nK(p.k))}</h2></div>${p.z ? `<p class="pq">Hoje quem trabalha aqui é ${esc(p.z)}.</p>` : ''}<div class="linha">${/chest/.test(p.k) ? '' : '<button data-a="girar">Girar (R)</button>'}<button data-a="copiar">Duplicar</button><button data-a="apagar">Apagar</button></div></section>`;
  if (BANC(p.k)) {
    const rs = D.crafts.filter(c => c.s.includes(p.k)).sort((a, b) => a.m - b.m), c = C.get(p.q);
    const exts = Object.entries(D.obras).filter(([, o]) => o.slot && M.encaixes(p)[o.slot]);
    h += `<section><div class="campo"><label>Receita<select id="pq"><option value="">Escolher…</option>${rs.map(c => `<option value="${c.id}"${c.id === p.q ? ' selected' : ''}>${esc(nI(c.out[0][0]))}${rs.filter(d => d.out[0][0] === c.out[0][0]).length > 1 ? ' com ' + esc(c.in.map(i => nI(i[0])).join(' e ')) : ''} (maestria ${c.m})</option>`).join('')}</select></label></div>
    ${c ? `<div class="flu">${c.in.map(i => `<button data-it="${i[0]}">${icI(i[0])}${i[1]} ${esc(nI(i[0]))}</button>`).join('')}<span class="seta">→</span>${c.out.map(i => `<button data-it="${i[0]}">${icI(i[0])}${i[1]} ${esc(nI(i[0]))}</button>`).join('')}</div>` : ''}
    <div class="campo"><label>Maestria do zumbi neste ramo (${CORT[D.estacoes[p.k]?.t] || ''})<input id="pm" type="number" min="0" max="30" value="${p.m || 0}"></label></div>
    ${Object.keys(M.encaixes(p)).map(s => { const o = exts.filter(([, o]) => o.slot === s); return o.length ? `<div class="campo"><label>Encaixe ${/small/.test(s) ? 'pequeno' : 'grande'} (cabe uma)<select data-slot="${s}"><option value="">Vazio</option>${o.map(([k]) => `<option value="${k}"${(p.e || []).includes(k) ? ' selected' : ''}>${esc(curto(nE(k)))}</option>`).join('')}</select></label></div>` : ''; }).join('')}</section>`;
  } else if (/chest/.test(p.k)) {
    const its = ['', ...new Set(D.crafts.filter(c => c.s.some(BANC)).flatMap(c => [...c.in, ...c.out].map(i => i[0])))], op = v => its.map(i => `<option value="${i}"${i === v ? ' selected' : ''}>${i ? esc(nI(i)) : 'Qualquer um'}</option>`).join('');
    const nb = sim.nos.find(n => n.p === p), dirs = nb ? [[2, 'de cima'], [3, 'da direita'], [0, 'de baixo'], [1, 'da esquerda']].filter(([d]) => nb.filhos.some(f => f.x === p.x + M.V[d][0] && f.y === p.y + M.V[d][1])) : [];
    h += `<section><div class="campo"><label>Abastecido à mão com<select id="ps">${op(p.s?.[0] || '').replace('Qualquer um', 'Nada (só o que a esteira traz)')}</select></label></div><p class="pq">Use para matéria que você ou um carregador traz. Conta como se nunca acabasse.</p>
    ${dirs.length ? '<h3>O que sai por cada lado</h3>' + dirs.map(([d, n]) => `<div class="campo"><label>Saída ${n}<select data-dir="${d}">${op(p.f?.[d] || '')}</select></label></div>`).join('') : '<p class="pq">Encoste uma esteira que se afaste do baú para tirar itens dele.</p>'}</section>`;
  } else h += `<section><p>${{ conveyor_cell: 'Leva um item por vez e anda uma casa a cada 2 segundos: até 30 itens por minuto.', conveyor_splitter: 'Entra por dois lados opostos e reparte entre os outros dois, um item para cada. Se um lado entope, manda tudo pelo outro.', conveyor_cell_underground: 'Passa por baixo de uma casa: serve para cruzar outra esteira. Já vem com a esteira de saída.', conveyor_cell_station: 'Fim de linha de onde um zumbi entregador leva os itens embora. A esteira entra por trás, de frente para a seta.' }[p.k] || ''}</p></section>`;
  $('painel').innerHTML = h + `<section id="pEst"></section><button data-a="limpa">Ver a oficina toda</button>`; painelNumeros(p);
}
$('painel').addEventListener('change', e => {
  const t = e.target, p = [...sel][0];
  if (t.id === 'pEner') { bifurca(); atual.energia = Math.max(0, +t.value || 0); t.blur(); return muda(); }
  if (!p) return; const i = atual.pecas.indexOf(p); antes(); const q = atual.pecas[i];
  if (t.id === 'pq') { q.q = t.value || undefined; const x = C.get(q.q)?.e; if (x && !(q.e || []).includes(x)) q.e = [...(q.e || []).filter(k => D.obras[k]?.slot !== D.obras[x]?.slot), x]; }
  if (t.id === 'pm') q.m = Math.max(0, +t.value || 0);
  if (t.dataset.slot) q.e = [...(q.e || []).filter(k => D.obras[k]?.slot !== t.dataset.slot), ...(t.value ? [t.value] : [])];
  if (t.id === 'ps') q.s = t.value ? [t.value] : undefined;
  if (t.dataset.dir) { q.f = { ...q.f }; if (t.value) q.f[t.dataset.dir] = t.value; else delete q.f[t.dataset.dir]; }
  t.blur(); sel = new Set([q]); muda(); painel();
});
$('painel').addEventListener('click', e => {
  const b = e.target.closest('button'); if (!b) return;
  if (b.dataset.i != null) { const p = atual.pecas[+b.dataset.i]; if (p) { sel = new Set([p]); centra(p); painel(); } }
  if (b.dataset.it) abreItem(b.dataset.it); if (b.dataset.a) acao(b.dataset.a);
});
function acao(a) {
  if (a === 'limpa') { sel.clear(); return painel(); }
  if (!sel.size) return;
  const ps = [...sel];
  if (a === 'apagar') { const ix = ps.map(p => atual.pecas.indexOf(p)); antes(); atual.pecas = atual.pecas.filter((_, i) => !ix.includes(i)); sel.clear(); muda(); painel(); }
  if (a === 'girar' && ps.length === 1) { const p = ps[0], i = atual.pecas.indexOf(p), g = { ...p, r: ((p.r || 0) + 1) % 4 }, m = motivo([g], new Set([p])); if (m) return diz(m, 1); antes(); atual.pecas[i] = g; sel = new Set([g]); muda(); painel(); }
  if (a === 'copiar') { const x0 = Math.min(...ps.map(p => p.x)), y0 = Math.min(...ps.map(p => p.y)); carimbo = ps.map(p => ({ ...limpo(p), z: undefined, x: p.x - x0, y: p.y - y0 })); ferr = 'carimbo'; paleta(); diz('Clique onde a cópia deve ficar. Esc cancela.'); }
}

/* ---------- desenho ---------- */
const chao = new Set(D.chao.map(c => c.join())), xs = D.chao.map(c => c[0]), ys = D.chao.map(c => c[1]);
const LIM = { x0: Math.min(...xs) - 2, x1: Math.max(...xs) + 2, y0: Math.min(...ys) - 4, y1: Math.max(...ys) + 2 }, GIZ = '#eef5ff', AM = '#ffd277';
function icone(g, i, x, y, t) { const n = IC[i]; if (n == null) return; g.imageSmoothingEnabled = false; g.drawImage(atlas, n % 24 * 48 + 8, (n / 24 | 0) * 48 + 8, 32, 32, x, y, t, t); }
// cam: {x,y = casa no canto de cima à esquerda, z = px por casa}
function desenha(g, W, H, cam, pecas, s, op = {}) {
  const z = cam.z, X = x => (x - cam.x) * z, Y = y => (cam.y - y) * z, R = (x, y, w, h) => [X(x), Y(y + h), w * z, h * z];
  if (!op.so) {
  g.fillStyle = '#122c57'; g.fillRect(0, 0, W, H); g.fillStyle = '#2b61ad';
  for (const c of D.chao) g.fillRect(X(c[0]), Y(c[1] + 1), z + .6, z + .6);
  g.strokeStyle = '#ffffff24'; g.lineWidth = 1; g.beginPath();
  for (const [x, y] of D.chao) { const a = Math.round(X(x)) + .5, b = Math.round(Y(y + 1)) + .5; g.moveTo(a + z, b); g.lineTo(a, b); g.lineTo(a, b + z); } g.stroke();
  for (const [id, x] of M.FONTES) { const [a, b, w, h] = R(x - 1, -22, 3, 3); g.fillStyle = '#0e2143'; g.fillRect(a, b, w, h); g.strokeStyle = AM; g.lineWidth = 2; g.strokeRect(a + 2, b + 2, w - 4, h - 4); const t = Math.min(64, z * 1.6); icone(g, D.itens[id]?.i, a + w / 2 - t / 2, b + h / 2 - t / 2, t); seta(g, X(x + .5), Y(-19) + z * .28, 2, z * .22, AM); }
  }
  const esteira = (x, y, r, auto) => { const cx = X(x + .5), cy = Y(y + .5); g.save(); g.translate(cx, cy); g.rotate([Math.PI, -Math.PI / 2, 0, Math.PI / 2][r]); g.fillStyle = auto ? '#1a4178' : '#173767'; g.fillRect(-z * .36, -z / 2, z * .72, z); g.strokeStyle = GIZ; g.lineWidth = Math.max(1, z / 22); g.beginPath(); g.moveTo(-z * .36, -z / 2); g.lineTo(-z * .36, z / 2); g.moveTo(z * .36, -z / 2); g.lineTo(z * .36, z / 2); g.stroke(); g.strokeStyle = '#a9c8f2'; const f = op.fase || 0; for (const k of [0, .5]) { const yy = z * (.5 - ((f + k) % 1)); g.globalAlpha = .75; g.beginPath(); g.moveTo(-z * .16, yy + z * .1); g.lineTo(0, yy - z * .04); g.lineTo(z * .16, yy + z * .1); g.stroke(); } g.restore(); };
  const nos = new Map((s?.nos || []).filter(n => n.t === 'bancada').map(n => [n.p, n]));
  for (const p of pecas) {
    const f = M.forma(p), ruim = op.ruim;
    if (ruim != null) g.globalAlpha = .72;
    if (BANC(p.k)) {
      const [a, b, w, h] = R(p.x, p.y, f.n, f.n), n = nos.get(p), c = C.get(p.q), cheio = f.auto ? 1 : 0;
      g.fillStyle = '#17396b'; g.fillRect(a + 1, b + 1, w - 2, h - 2); g.strokeStyle = GIZ; g.lineWidth = 2; g.strokeRect(a + 2, b + 2, w - 4, h - 4);
      for (const [sl, cs] of Object.entries(M.encaixes(p))) { const mx = Math.min(...cs.map(c => c[0])), my = Math.min(...cs.map(c => c[1])), ww = Math.max(...cs.map(c => c[0])) - mx + 1, hh = Math.max(...cs.map(c => c[1])) - my + 1, [q, u, v, t] = R(p.x + mx, p.y + my, ww, hh), e = (p.e || []).find(e => D.obras[e]?.slot === sl); g.setLineDash(e ? [] : [4, 4]); g.strokeStyle = e ? AM : '#9dbbe4'; g.lineWidth = 1.5; if (e) { g.fillStyle = '#6a5222'; g.fillRect(q + 4, u + 4, v - 8, t - 8); } g.strokeRect(q + 4, u + 4, v - 8, t - 8); g.setLineDash([]); if (e && z > 20) { g.fillStyle = '#fff3da'; g.font = `400 ${Math.max(11, z * .42)}px "Jersey 20",sans-serif`; g.textAlign = 'center'; g.textBaseline = 'middle'; g.save(); g.translate(q + v / 2, u + t / 2); if (t > v) g.rotate(-Math.PI / 2); g.fillText(curto(nE(e)).split(' ')[0].slice(0, 9), 0, 0, Math.max(v, t) - 10); g.restore(); } }
      if (f.auto) esteira(...f.auto, 1);
      const lado = f.n === 3 ? 2 : 1, ox = f.n === 3 ? (M.FAM(p.k) === 'forja' ? (p.r === 3 ? 0 : 1) : p.r === 3 ? 1 : 0) : 0, t = Math.min(lado * z * .86, 96), [q, u, v] = R(p.x + ox, p.y, lado, lado);
      icone(g, c ? D.itens[c.out[0][0]]?.i : D.estacoes[p.k]?.i, q + (v - t) / 2, u + (v - t) / 2, t);
      if (n?.c) { g.fillStyle = '#0b1a33'; g.fillRect(a + 6, b + h - 10, w - 12, 5); g.fillStyle = n.est === 'trabalha' ? '#8fce7a' : n.est === 'cheia' ? '#e06060' : '#e2a24a'; g.fillRect(a + 6, b + h - 10, (w - 12) * (n.est === 'trabalha' ? Math.min(1, (n.prog + n.sub / 10 * n.por) / n.c.d) : 1), 5); }
      for (const e of f.ent) { const d = e[1] < p.y ? 2 : e[1] >= p.y + f.n ? 0 : e[0] < p.x ? 3 : 1; seta(g, X(e[0] + .5) + M.V[d][0] * z * .4, Y(e[1] + .5) - M.V[d][1] * z * .4, d, z * .2, AM); }
      if (!f.auto) { const e = f.sai, d = e[1] < p.y ? 0 : e[0] < p.x ? 1 : e[0] >= p.x + f.n ? 3 : 2; seta(g, X(e[0] + .5) - M.V[d][0] * z * .4, Y(e[1] + .5) + M.V[d][1] * z * .4, d, z * .2, '#b8f0a4'); }
    } else if (p.k === 'conveyor_cell') esteira(p.x, p.y, p.r);
    else if (p.k === 'conveyor_cell_underground') { const [dx, dy] = M.V[p.r]; esteira(p.x, p.y, p.r); esteira(...f.auto, 1); g.strokeStyle = GIZ; g.setLineDash([5, 4]); g.lineWidth = 2; g.beginPath(); g.moveTo(X(p.x + .5), Y(p.y + .5)); g.lineTo(X(p.x + dx * 4 + .5), Y(p.y + dy * 4 + .5)); g.stroke(); g.setLineDash([]); for (const k of [1, 3]) { const [a, b, w] = R(p.x + dx * k, p.y + dy * k, 1, 1); g.fillStyle = '#0c1f40'; g.fillRect(a + 2, b + 2, w - 4, w - 4); g.strokeStyle = GIZ; g.strokeRect(a + 3, b + 3, w - 6, w - 6); seta(g, a + w / 2, b + w / 2, p.r, z * .24, GIZ); } }
    else { const [a, b, w] = R(p.x, p.y, 1, 1); g.lineWidth = 2; g.strokeStyle = GIZ;
      if (/chest/.test(p.k)) { g.fillStyle = p.s ? '#6a5222' : '#59401f'; g.fillRect(a + 2, b + 2, w - 4, w - 4); g.strokeStyle = p.s ? AM : GIZ; g.strokeRect(a + 3, b + 3, w - 6, w - 6); g.beginPath(); g.moveTo(a + 3, b + w * .4); g.lineTo(a + w - 3, b + w * .4); g.stroke(); const no = s?.nos.find(n => n.p === p), i = p.s?.[0] || (no && [...no.tem].filter(t => t[1] > 0).pop()?.[0]); if (i) icone(g, D.itens[i]?.i, a + w * .12, b + w * .14, w * .76); }
      else if (p.k === 'conveyor_splitter') { g.fillStyle = '#173767'; g.fillRect(a + 1, b + 1, w - 2, w - 2); g.beginPath(); g.moveTo(a + w / 2, b + 2); g.lineTo(a + w - 2, b + w / 2); g.lineTo(a + w / 2, b + w - 2); g.lineTo(a + 2, b + w / 2); g.closePath(); g.stroke(); for (const d of p.r % 2 ? [1, 3] : [0, 2]) seta(g, a + w / 2 + M.V[d][0] * w * .24, b + w / 2 - M.V[d][1] * w * .24, d, w * .18, '#b8f0a4'); }
      else { g.fillStyle = '#4d2350'; g.fillRect(a + 2, b + 2, w - 4, w - 4); g.strokeRect(a + 3, b + 3, w - 6, w - 6); seta(g, a + w / 2, b + w / 2, M.op(p.r), w * .25, AM); } }
    g.globalAlpha = 1;
    if (op.sel?.has(p) || ruim != null) { const cs = f.cel, a = Math.min(...cs.map(c => c[0])), b = Math.min(...cs.map(c => c[1])), w = Math.max(...cs.map(c => c[0])) - a + 1, h = Math.max(...cs.map(c => c[1])) - b + 1; g.strokeStyle = ruim ? '#ff6b6b' : AM; g.lineWidth = 3; g.strokeRect(...R(a, b, w, h)); if (ruim) { g.fillStyle = '#ff3b3b44'; g.fillRect(...R(a, b, w, h)); } }
  }
  if (s && ruimNada(op)) { const k = op.passo ?? 1; for (const n of s.nos) if (n.item && n.t !== 'bau') { let x = n.x, y = n.y; const d = n.de; if (d && k < 1) { let dx = d.x, dy = d.y; if (d.t === 'bancada') [dx, dy] = d.f.sai; if (d.t === 'tunel') { dx += M.V[d.r][0] * 3; dy += M.V[d.r][1] * 3; } x = dx + (x - dx) * k; y = dy + (y - dy) * k; } const t = Math.min(40, z * .78); icone(g, D.itens[n.item]?.i, X(x + .5) - t / 2, Y(y + .5) - t / 2, t); } }
  if (op.erros) for (const q of op.erros) if (q.p && q.g > 1) { const f = M.forma(q.p), a = X(q.p.x + f.n) - 9, b = Y(q.p.y + f.n) + 9; g.fillStyle = '#d8393f'; g.beginPath(); g.arc(a, b, 10, 0, 7); g.fill(); g.fillStyle = '#fff'; g.font = '700 15px sans-serif'; g.textAlign = 'center'; g.textBaseline = 'middle'; g.fillText('!', a, b + 1); }
}
const ruimNada = o => o.ruim == null;
function seta(g, x, y, d, t, cor) { g.fillStyle = cor; g.save(); g.translate(x, y); g.rotate([Math.PI, -Math.PI / 2, 0, Math.PI / 2][d]); g.beginPath(); g.moveTo(0, -t); g.lineTo(t, t * .8); g.lineTo(-t, t * .8); g.fill(); g.restore(); }

/* ---------- canvas da oficina ---------- */
const cv = $('cv'), g = cv.getContext('2d'); let W = 1, H = 1, cam = { x: LIM.x0, y: LIM.y1, z: 24 }, enq = false, ferr = 'sel', rot = 2, carimbo = null, mouse = null, arr = null, tDica = 0;
function cabe() { const ps = atual.pecas.flatMap(p => M.forma(p).cel), b = ps.length ? { x0: Math.min(...ps.map(c => c[0]), -18) - 1, x1: Math.max(...ps.map(c => c[0]), 9) + 2, y0: -22.3, y1: Math.max(...ps.map(c => c[1]), -6) + 2 } : LIM; cam.z = Math.max(10, Math.min(56, Math.min(W / (b.x1 - b.x0), H / (b.y1 - b.y0)))); cam.x = (b.x0 + b.x1) / 2 - W / cam.z / 2; cam.y = (b.y0 + b.y1) / 2 + H / cam.z / 2; }
function centra(p) { cam.z = Math.max(cam.z, 26); cam.x = p.x + 1.5 - W / cam.z / 2; cam.y = p.y + 1.5 + H / cam.z / 2; }
new ResizeObserver(() => { const r = $('folha').getBoundingClientRect(), d = devicePixelRatio || 1; if (!r.width) return; W = r.width; H = r.height; cv.width = W * d; cv.height = H * d; g.setTransform(d, 0, 0, d, 0, 0); if (!enq) { enq = true; cabe(); } }).observe($('folha'));
const casa = e => { const r = cv.getBoundingClientRect(), a = (e.clientX - r.left) / cam.z + cam.x, b = cam.y - (e.clientY - r.top) / cam.z; return { x: Math.floor(a), y: Math.floor(b), a, b, px: e.clientX, py: e.clientY }; };
const diz = (t, n) => { $('dica').textContent = t || ''; $('dica').className = n ? 'nao' : ''; clearTimeout(tDica); if (t) tDica = setTimeout(() => { $('dica').textContent = ''; }, 5000); };
const ocup = fora => { const m = new Map(); for (const p of atual.pecas) if (!fora?.has(p)) for (const c of M.forma(p).cel) m.set(c.join(), p); return m; };
const em = c => ocup().get(c.x + ',' + c.y);
const ESTEIRAS = ['conveyor_cell', 'conveyor_splitter'];
function motivo(ps, fora) { const o = ocup(fora); for (const p of ps) for (const c of M.forma(p).cel) { if (!chao.has(c.join())) return 'Aqui o jogo não deixa construir: fora do piso da oficina.'; const q = o.get(c.join()); if (q && !(ps.length === 1 && ESTEIRAS.includes(p.k) && ESTEIRAS.includes(q.k))) return `Ocupado por ${nK(q.k)}.`; } return ''; }
function poe(ps) { const m = motivo(ps); if (m) { diz(m, 1); return false; } antes(); const o = ocup(); for (const p of ps) { for (const c of M.forma(p).cel) { const q = o.get(c.join()); if (q) atual.pecas = atual.pecas.filter(r => r !== q); } atual.pecas.push(limpo(p)); } muda(); return true; }
const nova = c => ({ k: ferr, x: c.x - (BANC(ferr) ? 1 : 0), y: c.y - (BANC(ferr) ? 1 : 0), r: /chest/.test(ferr) ? 0 : rot, ...(BANC(ferr) ? { m: 5, e: [] } : {}) });
const fantasma = () => !mouse ? [] : ferr === 'carimbo' ? carimbo.map(p => ({ ...p, x: p.x + mouse.x, y: p.y + mouse.y })) : ferr === 'sel' || ferr === 'apaga' ? [] : [nova(mouse)];
function traco(c) {        // arrastar com a esteira: cada passo vira uma casa virada para onde a mão foi
  let { x, y } = arr.c; const novas = [];
  while (x !== c.x || y !== c.y) { const d = Math.abs(c.x - x) >= Math.abs(c.y - y) ? (c.x > x ? 3 : 1) : (c.y > y ? 2 : 0); novas.push([x, y, d]); x += M.V[d][0]; y += M.V[d][1]; arr.d = d; }
  novas.push([c.x, c.y, arr.d ?? rot]); arr.c = { x: c.x, y: c.y };
  for (const [x, y, d] of novas) { const q = ocup().get(x + ',' + y); if (!chao.has(x + ',' + y) || (q && q.k !== 'conveyor_cell')) continue; if (q) q.r = d; else atual.pecas.push({ k: 'conveyor_cell', x, y, r: d }); }
  if (arr.d != null) rot = arr.d; muda();
}
const dedos = new Map();
cv.addEventListener('pointerdown', e => {
  cv.focus({ preventScroll: true }); cv.setPointerCapture(e.pointerId); const c = casa(e); mouse = c; dedos.set(e.pointerId, e);
  if (dedos.size === 2) { const [a, b] = [...dedos.values()]; arr = { t: 'pinca', d: Math.hypot(a.clientX - b.clientX, a.clientY - b.clientY), z: cam.z }; return; }
  const p = em(c);
  if (e.button || espaco || (ferr === 'sel' && !p && e.pointerType === 'touch')) { arr = { t: 'pan', x: cam.x, y: cam.y, px: c.px, py: c.py, b: e.button }; return; }
  if (ferr === 'conveyor_cell') { const q = p; if (!chao.has(c.x + ',' + c.y)) return diz('Aqui o jogo não deixa construir: fora do piso da oficina.', 1); if (q && q.k !== 'conveyor_cell') return diz(`Ocupado por ${nK(q.k)}.`, 1); antes(); arr = { t: 'traco', c: { x: c.x, y: c.y } }; return traco(c); }
  if (ferr === 'apaga') { arr = { t: 'apaga' }; if (p) { const i = atual.pecas.indexOf(p); antes(); atual.pecas.splice(i, 1); arr.fez = 1; muda(); } return; }
  if (ferr === 'carimbo') { if (poe(fantasma())) { ferr = 'sel'; carimbo = null; paleta(); } return; }
  if (ferr !== 'sel') { if (poe([nova(c)])) { if (BANC(ferr)) { sel = new Set([atual.pecas.at(-1)]); ferr = 'sel'; paleta(); painel(); } } return; }
  if (p) { if (e.shiftKey) { sel.has(p) ? sel.delete(p) : sel.add(p); } else if (!sel.has(p)) sel = new Set([p]); arr = { t: 'move', c, dx: 0, dy: 0 }; painel(); }
  else { if (!e.shiftKey) sel.clear(); arr = { t: 'caixa', a: c, b: c }; painel(); }
});
cv.addEventListener('pointermove', e => {
  const c = casa(e); mouse = c; if (dedos.has(e.pointerId)) dedos.set(e.pointerId, e); if (!arr) return;
  if (arr.t === 'pinca' && dedos.size === 2) { const [a, b] = [...dedos.values()], r = cv.getBoundingClientRect(); zoom(arr.z * Math.hypot(a.clientX - b.clientX, a.clientY - b.clientY) / arr.d, (a.clientX + b.clientX) / 2 - r.left, (a.clientY + b.clientY) / 2 - r.top); }
  if (arr.t === 'pan') { cam.x = arr.x - (c.px - arr.px) / cam.z; cam.y = arr.y + (c.py - arr.py) / cam.z; }
  if (arr.t === 'traco' && (c.x !== arr.c.x || c.y !== arr.c.y)) traco(c);
  if (arr.t === 'apaga') { const p = em(c); if (p) { const i = atual.pecas.indexOf(p); if (!arr.fez) antes(); arr.fez = 1; atual.pecas.splice(i, 1); muda(); } }
  if (arr.t === 'move') { arr.dx = c.x - arr.c.x; arr.dy = c.y - arr.c.y; }
  if (arr.t === 'caixa') arr.b = c;
});
const solta = e => {
  dedos.delete(e.pointerId); const a = arr; arr = null; if (!a) return;
  if (a.t === 'move' && (a.dx || a.dy)) { const ps = [...sel], mv = ps.map(p => ({ ...p, x: p.x + a.dx, y: p.y + a.dy })), o = ocup(sel), m = mv.some(p => M.forma(p).cel.some(c => o.has(c.join()))) ? 'Ocupado.' : motivo(mv, sel); if (m) return diz('Não dá para mover para cá. ' + m, 1); const ix = ps.map(p => atual.pecas.indexOf(p)); antes(); ix.forEach((i, k) => { atual.pecas[i] = mv[k]; }); sel = new Set(mv); muda(); painel(); }
  if (a.t === 'caixa') { const x0 = Math.min(a.a.a, a.b.a), x1 = Math.max(a.a.a, a.b.a), y0 = Math.min(a.a.b, a.b.b), y1 = Math.max(a.a.b, a.b.b); if (x1 - x0 > .4 || y1 - y0 > .4) for (const p of atual.pecas) if (M.forma(p).cel.some(([x, y]) => x + 1 > x0 && x < x1 && y + 1 > y0 && y < y1)) sel.add(p); painel(); }
  if (a.t === 'traco') painel();
};
cv.addEventListener('pointerup', solta); cv.addEventListener('pointercancel', e => { dedos.delete(e.pointerId); arr = null; }); cv.addEventListener('pointerleave', () => { if (!arr) mouse = null; }); cv.addEventListener('contextmenu', e => e.preventDefault());
function zoom(z, px, py) { z = Math.max(9, Math.min(72, z)); const a = cam.x + px / cam.z, b = cam.y - py / cam.z; cam.z = z; cam.x = a - px / z; cam.y = b + py / z; }
cv.addEventListener('wheel', e => { e.preventDefault(); const r = cv.getBoundingClientRect(); zoom(cam.z * Math.exp(-e.deltaY / 500), e.clientX - r.left, e.clientY - r.top); }, { passive: false });
$('zMais').onclick = () => zoom(cam.z * 1.25, W / 2, H / 2); $('zMenos').onclick = () => zoom(cam.z / 1.25, W / 2, H / 2); $('zTudo').onclick = cabe;
let espaco = false;
addEventListener('keyup', e => { if (e.code === 'Space') espaco = false; });
addEventListener('keydown', e => {
  if (!$('p-oficina').classList.contains('on') || e.target.closest?.('input,select,textarea,dialog')) return; const k = e.key.toLowerCase(), ct = e.ctrlKey || e.metaKey;
  if (ct && k === 'z') { e.preventDefault(); e.shiftKey ? volta(refaz, desf) : volta(desf, refaz); painel(); } else if (ct && k === 'y') { e.preventDefault(); volta(refaz, desf); painel(); }
  else if (ct && (k === 'd' || k === 'c')) { if (sel.size) { e.preventDefault(); acao('copiar'); } } else if (ct) return;
  else if (e.code === 'Space' && e.target === cv) { e.preventDefault(); espaco = true; }
  else if (k === 'r') { if (ferr === 'sel') acao('girar'); else if (ferr !== 'carimbo') rot = (rot + 1) % 4; }
  else if (k === 'delete' || k === 'backspace') { if (sel.size) { e.preventDefault(); acao('apagar'); } } else if (k === 'escape') { ferr = 'sel'; carimbo = null; sel.clear(); paleta(); painel(); diz(''); }
  else if ('veb'.includes(k) && k.length === 1) { ferr = { v: 'sel', e: 'apaga', b: 'conveyor_cell' }[k]; paleta(); }
});
const PALETA = [['sel', 'Selecionar (V)'], ['apaga', 'Apagar (E)'], ['conveyor_cell', 'Esteira (B)'], ['conveyor_splitter', 'Divisor'], ['conveyor_cell_underground', 'Subterrânea'], ['conveyor_chest_t1', 'Baú I'], ['conveyor_chest_t2', 'Baú II'], ['conveyor_cell_station', 'Estação'], ['conveyor_furnace_t1'], ['conveyor_furnace_t2'], ['conveyor_assemblybench_t1'], ['conveyor_assemblybench_t2'], ['conveyor_assemblybench_t3'], ['conveyor_kitchen_t1'], ['conveyor_kitchen_t2']].filter(([k]) => k.length < 6 || D.obras[k]);
function paleta() {
  const el = $('paleta'); if (!el.children.length) {
    el.innerHTML = PALETA.map(([k, n]) => `<button data-k="${k}"><canvas width="88" height="88"></canvas>${esc(n || nK(k))}</button>`).join('');
    for (const b of el.children) { const k = b.dataset.k, c = b.firstChild.getContext('2d'); if (BANC(k)) icone(c, D.estacoes[k]?.i, 0, 0, 88); else if (D.obras[k]) { const t = k === 'conveyor_cell_underground'; desenha(c, 88, 88, t ? { x: -.1, y: 2.75, z: 17 } : { x: 0, y: 1, z: 88 }, [{ k, x: 0, y: t ? 0 : 0, r: t ? 3 : k.endsWith('splitter') ? 1 : 2 }], null); } else { c.strokeStyle = '#fff'; c.fillStyle = '#fff'; c.lineWidth = 7; c.beginPath(); if (k === 'sel') { c.moveTo(26, 14); c.lineTo(26, 70); c.lineTo(40, 56); c.lineTo(50, 76); c.lineTo(60, 71); c.lineTo(50, 52); c.lineTo(68, 50); c.fill(); } else { c.moveTo(22, 22); c.lineTo(66, 66); c.moveTo(66, 22); c.lineTo(22, 66); c.stroke(); } } }
    el.onclick = e => { const b = e.target.closest('button'); if (!b) return; ferr = b.dataset.k; sel.clear(); paleta(); painel(); diz(ferr === 'conveyor_cell' ? 'Arraste para traçar a esteira; ela segue a direção da mão. R gira.' : D.obras[ferr] ? 'Clique para colocar. R gira antes de soltar.' : ''); };
  }
  for (const b of el.children) { b.classList.toggle('on', b.dataset.k === ferr); b.setAttribute('aria-pressed', b.dataset.k === ferr); } cv.style.cursor = ferr === 'sel' ? 'default' : 'crosshair';
}
/* laço */
const minis = []; let t0 = 0;
function anda(s, o, dt, v) { o.ac = (o.ac || 0) + dt * v; let n = 0; while (o.ac >= 1 && n++ < 240) { o.ac -= 1; s.segundo(); } o.passo = Math.min(1, ((s.t % 2) + o.ac) / 2 * 1.35); if (s.ligada) o.fase = ((s.t + o.ac) / 2) % 1; }
const oOf = {};
function quadro(t) {
  const dt = Math.min(.1, (t - t0) / 1000); t0 = t;
  if ($('p-oficina').classList.contains('on')) {
    if (tocando) anda(sim, oOf, dt, +$('vel').value);
    const mv = arr?.t === 'move' && (arr.dx || arr.dy) ? [...sel].map(p => ({ ...p, x: p.x + arr.dx, y: p.y + arr.dy })) : null;
    desenha(g, W, H, cam, atual.pecas, sim, { ...oOf, sel, erros: problemas });
    const f = mv || fantasma(); if (f.length) { const r = mv ? (mv.some(p => { const o = ocup(sel); return M.forma(p).cel.some(c => o.has(c.join()) || !chao.has(c.join())); })) : !!motivo(f); sobre(f, r); }
    if (arr?.t === 'caixa') { const X = a => (a - cam.x) * cam.z, Y = b => (cam.y - b) * cam.z; g.strokeStyle = AM; g.lineWidth = 2; g.setLineDash([6, 4]); g.strokeRect(X(arr.a.a), Y(arr.a.b), X(arr.b.a) - X(arr.a.a), Y(arr.b.b) - Y(arr.a.b)); g.setLineDash([]); }
  } else if ($('p-como-funciona').classList.contains('on')) for (const m of minis) { const r = m.c.getBoundingClientRect(); if (r.bottom < 0 || r.top > innerHeight || !r.width) continue; const d = devicePixelRatio || 1; if (m.c.width !== Math.round(r.width * d)) { m.c.width = Math.round(r.width * d); m.c.height = Math.round(r.height * d); m.pronto = 0; } if (!calmo) anda(m.s, m.o, dt, 6); else if (m.pronto) continue; m.pronto = 1; const z = Math.min(r.width / m.w, r.height / m.h); m.g.setTransform(d, 0, 0, d, 0, 0); desenha(m.g, r.width, r.height, { z, x: m.x - (r.width / z - m.w) / 2, y: m.y + (r.height / z - m.h) / 2 }, m.pecas, m.s, m.o); }
  requestAnimationFrame(quadro);
}
const sobre = (ps, ruim) => desenha(g, W, H, cam, ps, null, { ruim, so: 1 });      // só as peças, por cima do que já está

/* ---------- barra ---------- */
$('bp').onchange = e => { const b = bps.get(e.target.value); if (b) { abre(b); cabe(); } };
$('bNovo').onclick = () => { let n = 1; while ([...bps.values()].some(b => b.nome === 'Blueprint ' + n)) n++; novo('Blueprint ' + n, []); painel(); };
$('bCopiar').onclick = () => novo(atual.nome.replace(/ \(dia \d+\)$/, '') + ' (cópia)', limpo(atual.pecas), atual.energia);
$('bDesfaz').onclick = () => { volta(desf, refaz); painel(); }; $('bRefaz').onclick = () => { volta(refaz, desf); painel(); };
const play = () => { $('bPlay').textContent = tocando ? 'Pausar' : 'Rodar'; }; $('bPlay').onclick = () => { tocando = !tocando; play(); }; play();
const dlg = (h, f) => { const d = $('dlg'); d.innerHTML = h; d.showModal(); d.onclick = e => { const b = e.target.closest('button'); if (!b) return; if (b.value !== 'fica' && f(b.value, d) === false) return; d.close(); }; };
$('bNome').onclick = () => dlg(`<h2>Renomear blueprint</h2><p><input id="dNome" maxlength="60" value="${esc(atual.nome)}"></p><div class="linha"><button class="forte" value="ok">Renomear</button><button value="fica">Cancelar</button></div>`, v => { const n = $('dNome').value.trim(); if (v === 'ok' && n) { atual.nome = n; salvar(); listaBps(); } });
$('bExcluir').onclick = () => dlg(`<h2>Excluir “${esc(atual.nome)}”?</h2><p>Não dá para desfazer.</p><div class="linha"><button class="forte" value="ok">Excluir</button><button value="fica">Manter</button></div>`, async v => { if (v !== 'ok') return; const id = atual.id; clearTimeout(tSalva); bps.delete(id); LS.grava(); abre(SAVE); try { if (db) await db.doc('blueprints/' + id).delete(); } catch { status('Não excluiu na nuvem'); } });
$('bTexto').onclick = () => dlg(`<h2>Exportar ou importar</h2><p>Este texto é o blueprint inteiro. Copie para guardar, ou cole outro e importe.</p><textarea id="dTxt" spellcheck="false"></textarea><p id="dErro" role="status"></p><div class="linha"><button class="forte" value="copia">Copiar</button><button value="importa">Importar o texto</button><button value="fica">Fechar</button></div>`, v => {
  if (v === 'copia') { navigator.clipboard.writeText($('dTxt').value).then(() => { $('dErro').textContent = 'Copiado.'; }, () => { $('dTxt').select(); $('dErro').textContent = 'Use Ctrl+C: o texto já está selecionado.'; }); return false; }
  try { const o = JSON.parse($('dTxt').value), ps = o.pecas.filter(p => D.obras[p.k] && Number.isInteger(p.x) && Number.isInteger(p.y) && p.r >= 0 && p.r < 4); if (!ps.length) throw 0; novo(String(o.nome || 'Importado').slice(0, 60), ps, +o.energia || D.energia); cabe(); } catch { $('dErro').textContent = 'Este texto não é um blueprint exportado daqui.'; return false; }
}) || ($('dTxt').value = JSON.stringify({ gk2: 1, nome: atual.nome, energia: atual.energia, pecas: atual.pecas }));

/* ---------- receitas ---------- */
const faz = new Map(), usa = new Map(); for (const c of D.crafts) { for (const o of c.out) (faz.get(o[0]) || faz.set(o[0], []).get(o[0])).push(c); for (const i of c.in) (usa.get(i[0]) || usa.set(i[0], []).get(i[0])).push(c); }
const ordem = Object.keys(D.itens).sort((a, b) => nI(a).localeCompare(nI(b), 'pt')); let aberto = 'building_kit_1';
const porDia = (c, m, k) => { const t = duracao(c, m, k); return t === Infinity ? 0 : M.DIA / t; };
function duracao(c, m, k = c.s[0]) { const e = D.estacoes[k]; if (BANC(k)) return M.ciclo(c, m, 2); if (c.auto) return c.d * (+e?.auto || 5); const por = Math.min(3, Math.floor(m / (c.m || 1))); return por ? Math.ceil(c.d / por) * 10 : Infinity; }
$('rEst').innerHTML = '<option value="">Todas</option>' + Object.entries(D.estacoes).sort((a, b) => a[1].n[0].localeCompare(b[1].n[0], 'pt')).map(([k, e]) => `<option value="${k}">${esc(e.n[0])}</option>`).join('');
function lista() {
  const q = norm($('rBusca').value.trim()), s = $('rEst').value, v = ordem.filter(i => (!q || D.itens[i].n.some(n => norm(n).includes(q))) && (!s || faz.get(i)?.some(c => c.s.includes(s))));
  $('rLista').innerHTML = v.map(i => `<button data-it="${esc(i)}" class="${i === aberto ? 'on' : ''}">${icI(i)}<span>${esc(nI(i))}</span><small>${faz.get(i) ? esc(nK((s && faz.get(i).find(c => c.s.includes(s)) ? s : faz.get(i)[0].s[0]))) : 'só ingrediente'}</small></button>`).join('') || '<p>Nada liberado com esse nome. Tente em inglês ou limpe a estação.</p>';
  if (v.length && !v.includes(aberto)) { aberto = v[0]; $('rLista').firstChild.classList.add('on'); } ficha();
}
function cartao(c) {
  const m = Math.max(1, +$('rM').value || 1), por = Math.min(3, Math.floor(m / (c.m || 1))), k = c.s.at(-1), t = duracao(c, m, k), pk = c.out.filter(o => o[2]);
  return `<div class="rec"><div class="tit">${ic(D.estacoes[k]?.i)}<h3>${c.s.map(s => esc(nK(s))).join(' ou ')}</h3></div><div class="flu">${c.in.map(i => `<button data-it="${esc(i[0])}">${icI(i[0])}${i[1]} ${esc(nI(i[0]))}</button>`).join('')}<span class="seta">→</span>${c.out.map(o => `<button data-it="${esc(o[0])}">${icI(o[0])}${o[1]} ${esc(nI(o[0]))}${o[3] ? ' (chance)' : ''}</button>`).join('')}</div>
  <div>${c.d} células${c.auto ? '' : `, maestria ${c.m} (${CORT[D.estacoes[k]?.t] || ''})`}${c.e ? `, exige <b>${esc(nE(c.e))}</b>${D.ext[c.e]?.tem ? '' : ', que você ainda não construiu'}` : ''}.${pk.length ? ' ' + pk.map(o => `+${o[2][0]} com o perk ${esc(D.perks[o[2][1]]?.[0] || o[2][1])}`).join(', ') + '.' : ''}</div>
  <div class="pq">${c.auto ? `Trabalha sozinha: ${tempo(t)}.` : c.star ? 'Receita com estrela: abaixo da maestria ainda há chance de avançar.' : por ? `Zumbi com maestria ${m}: ${por} por golpe, ${tempo(t)} por lote, ${FL(M.DIA / t * c.out[0][1])} por dia.` : `Zumbi com maestria ${m} não começa.`}</div></div>`;
}
function ficha() {
  const i = aberto, f = faz.get(i) || [], u = usa.get(i) || [];
  $('rFicha').innerHTML = `<div class="tit">${icI(i)}<h2>${esc(nI(i))}</h2></div><p class="pq">${esc(D.itens[i]?.n[1])}</p>${f.length ? `<h3>Como fazer</h3>${f.map(cartao).join('')}<p><button class="forte" data-calc="${esc(i)}">Calcular produção</button></p>` : '<p>Nenhuma receita liberada faz este item: vem de coleta, compra, missão ou de algo que você ainda não desbloqueou.</p>'}${u.length ? `<h3>Serve para</h3><div class="flu">${[...new Set(u.flatMap(c => c.out.map(o => o[0])))].map(o => `<button data-it="${esc(o)}">${icI(o)}${esc(nI(o))}</button>`).join('')}</div>` : ''}`; $('rFicha').scrollTop = 0;
}
function abreItem(i) { aberto = i; if (location.hash !== '#receitas') location.hash = 'receitas'; $('rBusca').value = ''; $('rEst').value = ''; lista(); $('rLista').querySelector('.on')?.scrollIntoView({ block: 'nearest' }); }
for (const el of [$('rLista'), $('rFicha')]) el.onclick = e => { const b = e.target.closest('button'); if (!b) return; if (b.dataset.calc) { $('cItem').value = nI(b.dataset.calc); location.hash = 'calculadora'; return calcula(); } aberto = b.dataset.it; if (el.id === 'rFicha') return abreItem(aberto); for (const x of el.children) x.classList?.toggle('on', x === b); ficha(); };
$('rBusca').oninput = lista; $('rEst').onchange = lista; $('rM').oninput = ficha;

/* ---------- calculadora ---------- */
$('cNomes').innerHTML = ordem.filter(i => faz.get(i)).map(i => `<option value="${esc(nI(i))}">`).join(''); $('cItem').value = nI('box_empty'); const escolha = {}; let plano = [];
function melhor(i) { const f = (faz.get(i) || []).filter(c => c.out.some(o => o[0] === i && !o[3])); if (escolha[i] === '') return null; if (escolha[i]) return C.get(escolha[i]); const of = $('cPref').value === '1', nota = c => (c.s.some(BANC) === of ? 0 : 100) + (c.e && !D.ext[c.e]?.tem ? 10 : 0) + c.in.length + c.m / 20; return [...f].sort((a, b) => nota(a) - nota(b))[0]; }
function calcula() {
  const txt = norm($('cItem').value.trim()), al = ordem.find(i => faz.get(i) && norm(nI(i)) === txt) || ordem.find(i => faz.get(i) && D.itens[i].n.some(n => norm(n) === txt)), q = Math.max(0, +$('cQtd').value || 0), m = Math.max(1, +$('cM').value || 1);
  if (!al) { $('cSaida').innerHTML = '<p>Escolha um item da lista.</p>'; return; }
  const nec = new Map(), cru = new Map(), ord = [], coleta = new Map();
  const visita = (i, n, cam, prof) => { const c = !cam.includes(i) && prof < 12 ? melhor(i) : null; if (!c || (!c.in.length && prof)) { if (c) coleta.set(i, nK(c.s.at(-1))); soma(cru, i, n); return; } const o = c.out.find(o => o[0] === i)[1], l = n / o; if (!nec.has(c)) ord.push([c, i]); soma(nec, c, l); for (const [j, k] of c.in) visita(j, l * k, [...cam, i], prof + 1); };
  visita(al, q, [], 0);
  plano = ord.map(([c, i]) => { const l = nec.get(c), k = c.s.filter(s => D.estacoes[s].tem).at(-1) || c.s.at(-1), pode = c.auto || m >= c.m, pd = porDia(c, Math.max(m, c.m), k); return { c, i, l, k, pode, n: l / pd, t: duracao(c, Math.max(m, c.m), k) }; });
  const of = plano.filter(p => BANC(p.k)), pior = [...plano].sort((a, b) => b.n / Math.ceil(b.n) - a.n / Math.ceil(a.n))[0], tr = plano.filter(p => !p.pode), com = plano.filter(p => p.pode);
  $('cSaida').innerHTML = `<div class="tit">${icI(al)}<h2>${esc(nI(al))}, ${FL(q)} por dia: ${(n => n + (n > 1 ? ' postos' : ' posto') + ' de trabalho')(plano.reduce((a, p) => a + Math.max(1, Math.ceil(p.n - 1e-6)), 0))}</h2></div><p class="pq">Um dia do jogo dura 7 min 30 s. Perks que aumentam a produção não entram na conta.</p>
  ${tr.length ? `<div class="aviso">Com maestria ${m} estas não começam: ${tr.map(p => `${esc(nI(p.i))} (pede ${p.c.m})`).join(', ')}. A conta usa a mínima.</div>` : ''}
  ${plano.map(p => { const n = Math.ceil(p.n - 1e-6) || 1, f = p.n / n, alt = (faz.get(p.i) || []).filter(c => c.out.some(o => o[0] === p.i && !o[3])); return `<div class="pass"><div class="tit">${icI(p.i)}<div>${esc(nI(p.i))}<div class="pq">${FL(p.l * p.c.out.find(o => o[0] === p.i)[1])} por dia</div></div></div><div class="onde">${esc(nK(p.k))}<div class="pq">${tempo(p.t)} por lote${p.c.e ? ', com ' + esc(curto(nE(p.c.e))) : ''}</div>${p.i !== al || alt.length > 1 ? `<select data-esc="${esc(p.i)}" aria-label="Receita de ${esc(nI(p.i))}">${alt.map(c => `<option value="${c.id}"${c === p.c ? ' selected' : ''}>${esc(c.in.map(i => i[1] + ' ' + nI(i[0])).join(' + '))}</option>`).join('')}${p.i !== al ? '<option value="">Já tenho, não fabricar</option>' : ''}</select>` : ''}</div><div><span class="num">${n}</span> ${n > 1 ? 'postos' : 'posto'}</div><div><div class="med"><i class="${p === pior ? 'e' : 'w'}" style="width:${f * 100}%"></i></div><span class="pq">${Math.round(f * 100)}% ocupado${p === pior && plano.length > 1 ? ': é o gargalo' : ''}</span></div></div>`; }).join('')}
  <h3 style="margin-top:22px">Matéria-prima por dia</h3><div class="cru">${[...cru].sort((a, b) => b[1] - a[1]).map(([i, n]) => `<div class="li">${icI(i)}<span>${esc(nI(i))}${coleta.has(i) ? `<br><small class="pq">${esc(coleta.get(i))}</small>` : ''}</span>${escolha[i] === '' ? `<button data-volta="${esc(i)}">Fabricar</button>` : ''}<b>${FL(n)}</b></div>`).join('')}</div>
  ${of.length ? `<p style="margin-top:20px"><button class="forte" id="cLeva">Abrir estas bancadas em um blueprint novo</button></p>` : ''}`;
}
$('cSaida').onchange = e => { const i = e.target.dataset.esc; if (i) { escolha[i] = e.target.value; calcula(); } };
$('cSaida').onclick = e => {
  const b = e.target.closest('button'); if (!b) return; if (b.dataset.volta) { delete escolha[b.dataset.volta]; return calcula(); }
  if (b.id !== 'cLeva') return; const ps = [], oc = new Set(), m = +$('cM').value || 1;
  for (const p of [...plano].reverse()) if (BANC(p.k)) for (let n = Math.ceil(p.n - 1e-6) || 1; n--;) busca: for (let y = -17; y < 6; y += 5) for (let x = -17; x < 12; x++) { const q = { k: p.k, x, y, r: 1, q: p.c.id, m: Math.max(m, p.c.m), e: p.c.e ? [p.c.e] : [] }, v = []; for (let a = -1; a < 4; a++) for (let b = 0; b < 3; b++) v.push((x + a) + ',' + (y + b)); if (M.forma(q).cel.every(c => chao.has(c.join())) && !v.some(c => oc.has(c))) { M.forma(q).cel.forEach(c => oc.add(c.join())); ps.push(q); break busca; } }
  novo(($('cQtd').value + ' ' + $('cItem').value + ' por dia').slice(0, 60), ps); location.hash = 'oficina'; enq = false; setTimeout(cabe, 60); diz('As bancadas estão no lugar, sem esteira. Ligue as entradas amarelas e a saída verde.');
};
for (const i of ['cItem', 'cQtd', 'cM', 'cPref']) $(i).addEventListener('input', calcula);

/* ---------- como funciona ---------- */
const e = (x, y, r) => ({ k: 'conveyor_cell', x, y, r }), fj = { k: 'conveyor_furnace_t1', x: -9, y: -17, r: 1, q: 'conv_brick', m: 4, e: [] }, ba = (x, y) => ({ k: 'conveyor_chest_t1', x, y, r: 0 }), mist = [e(-9, -19, 3), e(-8, -19, 3), e(-5, -19, 1), e(-6, -19, 1), e(-7, -19, 2)];
const LIC = [
  ['Esteira misturada entope', 'A Forja pede 2 Argilas e 1 Carvão e pega <b>uma unidade por passo</b>, só do que ainda falta. Aqui as duas matérias dividem uma esteira que acaba na entrada. Quando chega um segundo Carvão antes da hora, ele fica parado na ponta e a linha morre.', [...mist, e(-7, -18, 2), fj, ba(-9, -14)]],
  ['Saída 1: deixe passar', 'A entrada lê qualquer esteira que <b>passe</b> por ela, não só a que termina ali. Vire a esteira para o lado e leve o resto a um baú: a Forja pega o que precisa e o excesso segue viagem.', [...mist, e(-7, -18, 3), e(-6, -18, 3), ba(-5, -18), fj, ba(-9, -14)]],
  ['Saída 2: uma entrada para cada', 'Toda bancada tem duas entradas. Um ingrediente em cada uma nunca entope, e abastece na metade do tempo. É o desenho mais seguro para receitas de dois ingredientes.', [e(-9, -19, 2), e(-9, -18, 2), e(-5, -19, 1), e(-6, -19, 1), e(-7, -19, 2), e(-7, -18, 2), fj, ba(-9, -14)]],
  ['O divisor alterna', 'Entra por um eixo e sai pelo outro, um item para cada lado. Se um lado enche, o outro recebe tudo. Serve para alimentar duas bancadas iguais com a mesma esteira.', [e(-5, -19, 2), e(-5, -18, 2), { k: 'conveyor_splitter', x: -5, y: -17, r: 1 }, e(-6, -17, 1), ba(-7, -17), e(-4, -17, 3), ba(-3, -17)]]];
$('p-como-funciona').innerHTML = `<section><div class="in"><div><h2>Zumbi trabalha em golpes de 10 segundos</h2><p>Cada receita custa um número de células. A cada golpe o zumbi preenche <b>maestria ÷ exigida</b>, arredondado para baixo, até 3. Por isso 5 de maestria em receita de 3 rende o mesmo que 3: o salto só vem em 6.</p><p id="gTxt"></p></div><div><label>Maestria do zumbi: <b id="gV"></b><input id="gM" type="range" min="1" max="15" value="4"></label><label>Maestria exigida: <b id="gVL"></b><input id="gL" type="range" min="1" max="8" value="3"></label><div class="grade" id="gG"></div></div></div></section>
${LIC.map((l, i) => `<section><div class="in"><div><h2>${l[0]}</h2><p>${l[1]}</p><button data-l="${i}">Abrir no blueprint</button></div><canvas id="m${i}" role="img" aria-label="${l[0]}"></canvas></div></section>`).join('')}
<section><h2 style="max-width:1180px;margin:0 auto 16px">Números para guardar</h2><div class="fatos">${[['30 por minuto', 'é o que uma esteira leva. Um lote de 8 células leva de 30 a 80 segundos, então uma esteira alimenta várias bancadas.'], ['1 de energia', 'por casa de esteira, divisor ou estação. Bancada e baú não gastam. Se faltar 1, para tudo.'], ['12 de energia', 'por zumbi no carrossel, mais 8 por nível do perk de esteiras. Cada carrossel tem 4 vagas.'], ['2 encaixes', 'por bancada: um pequeno e um grande. Martelo e Roda de Fiar disputam o mesmo, então a bancada não faz as duas coisas.'], ['Não guarda estoque', 'A bancada só recebe ingrediente entre um lote e outro. Mais de 5 passos de entrega custam um golpe inteiro; use as duas entradas.'], ['Baú ensina a linha', 'Cada lado do baú pode soltar um item escolhido. Um baú no meio separa o que veio misturado.']].map(f => `<div><div class="num">${f[0]}</div>${f[1]}</div>`).join('')}</div></section>`;
LIC.forEach((l, i) => { const c = $('m' + i); minis.push({ c, g: c.getContext('2d'), pecas: l[2], s: M.simular(l[2], C, 99), o: {}, x: -11, y: -12.6, w: 10, h: 9.6 }); });
$('p-como-funciona').addEventListener('click', ev => { const i = ev.target.dataset?.l; if (i == null) return; novo('Lição: ' + LIC[i][0], limpo(LIC[i][2])); location.hash = 'oficina'; setTimeout(cabe, 60); });
function golpes() { const m = +$('gM').value, l = +$('gL').value, p = Math.min(3, Math.floor(m / l)); $('gV').textContent = m; $('gVL').textContent = l; const n = p ? Math.ceil(8 / p) : 0; $('gG').innerHTML = Array.from({ length: 8 }, (_, i) => `<i style="background:${p ? ['#f0bd62', '#8fce7a', '#8ab7f0'][(i / p | 0) % 3] : 'none'}">${p ? (i / p | 0) + 1 : ''}</i>`).join(''); $('gTxt').innerHTML = p ? `Uma receita de 8 células sai em <b>${n} golpes: ${tempo(n * 10)}</b>. ${p < 3 ? `O próximo salto é na maestria ${(p + 1) * l}.` : 'Este já é o máximo.'}` : `Abaixo da exigida ele <b>nem começa</b>, e sem trabalhar não ganha pontos. Dê uma ferramenta do ramo ou um perk.`; }
$('gM').oninput = $('gL').oninput = golpes; golpes();

/* ---------- abas e início ---------- */
function aba() { const h = ['oficina', 'receitas', 'calculadora', 'como-funciona'].includes(location.hash.slice(1)) ? location.hash.slice(1) : 'oficina'; document.querySelectorAll('.aba').forEach(m => m.classList.toggle('on', m.id === 'p-' + h)); document.querySelectorAll('#abas a').forEach(a => { const on = a.hash === '#' + h; a.classList.toggle('on', on); on ? a.setAttribute('aria-current', 'page') : a.removeAttribute('aria-current'); }); if (h !== 'oficina') scrollTo(0, 0); }
addEventListener('hashchange', aba);
function comeca(d = {}) { if (d.pecas) { atual = d; if (d.id !== 'save') bps.set(d.id, limpo(d)); } for (const k of ['rBusca', 'rM', 'cItem', 'cQtd', 'cM', 'cPref']) if (d.campos?.[k] != null) $(k).value = d.campos[k]; if (d.aberto) aberto = d.aberto; aba(); paleta(); listaBps(); muda(0); lista(); calcula(); requestAnimationFrame(quadro); }
const hot = window.claude?.hot; hot?.snapshot?.(() => ({ ...limpo(atual), aberto, campos: Object.fromEntries(['rBusca', 'rM', 'cItem', 'cQtd', 'cM', 'cPref'].map(k => [k, $(k).value])) }));
hot?.ready ? hot.ready(comeca) : comeca(hot?.data ?? {});
window.__plan = { get atual() { return atual; }, get med() { return med; }, get cam() { return cam; }, get problemas() { return problemas; } };
if (window.claude?.use) { db = await claude.use('db'); if (!db) return status('Blueprints ficam só neste navegador');
  db.collection('blueprints').onSnapshot(sn => {
    if (sn.metadata?.fromCache) return; const vivos = new Set(); for (const d of sn.docs) { vivos.add(d.id); if (d.id === atual.id && (sujo || gravando)) continue; const b = { id: d.id, ...limpo(d.data()) }; if (!Array.isArray(b.pecas)) continue; const v = bps.get(d.id); bps.set(d.id, b); if (d.id === atual.id && b.ts > (v?.ts || 0)) abre(b); }
    const prim = !lido; lido = true; if (prim) { const falta = [...bps.values()].filter(b => b.id !== 'save' && !vivos.has(b.id)); for (const b of falta) db.doc('blueprints/' + b.id).set(limpo({ nome: b.nome, pecas: b.pecas, energia: b.energia, ts: b.ts || Date.now() })).catch(() => {}); } else for (const id of [...bps.keys()]) if (id !== 'save' && id !== atual.id && !vivos.has(id)) bps.delete(id);
    LS.grava(); listaBps();
  }, () => status('Sem acesso à nuvem; guardado neste navegador')); }
})();
