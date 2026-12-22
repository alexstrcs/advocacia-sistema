// Núcleo da tela web: utilitários, chamadas à API, rotas e pesquisa rápida. Sem dependências externas.
"use strict";

const app = document.getElementById("app");
/** Usuário logado ({ id, nome, email, perfil }); null antes do login. */
let sessao = null;
let nomeEscritorio = "";
const PERFIS = { Administrador: "Administrador", Advogado: "Advogado", Secretaria: "Secretaria" };
const ehAdmin = () => sessao?.perfil === "Administrador";
/** Cobrança e valores: só o administrador e quem tem "Acesso financeiro" marcado em Usuários. */
const temFinanceiro = () => ehAdmin() || !!sessao?.financeiro;

// ---------- formatação ----------

const esc = (s) => String(s ?? "").replace(/[&<>"']/g, (c) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));
const data = (iso) => (iso ? new Date(iso.length === 10 ? iso + "T00:00" : iso).toLocaleDateString("pt-BR") : "");
const dataHora = (iso) => (iso ? new Date(iso).toLocaleString("pt-BR", { dateStyle: "short", timeStyle: "short" }) : "");
// Meia-noite = compromisso sem hora (prazo ou evento de dia inteiro do Google).
const hora = (iso) => (iso.slice(11, 16) === "00:00" ? "dia todo" : iso.slice(11, 16));
const tamanho = (b) => (b > 1048576 ? (b / 1048576).toFixed(1) + " MB" : Math.max(1, Math.round(b / 1024)) + " KB");
const docFmt = (d) => !d ? "" : d.length === 11 ? d.replace(/(\d{3})(\d{3})(\d{3})(\d{2})/, "$1.$2.$3-$4")
  : d.length === 14 ? d.replace(/(\d{2})(\d{3})(\d{3})(\d{4})(\d{2})/, "$1.$2.$3/$4-$5") : d;
const foneFmt = (d) => !d ? "" : d.length === 11 ? d.replace(/(\d{2})(\d{5})(\d{4})/, "($1) $2-$3")
  : d.length === 10 ? d.replace(/(\d{2})(\d{4})(\d{4})/, "($1) $2-$3") : d;
/** Data local no formato AAAA-MM-DD. */
const isoDia = (d) => `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-${String(d.getDate()).padStart(2, "0")}`;
const hojeIso = () => isoDia(new Date());
/** Número para o link wa.me: 55 + DDD + número. */
const waNum = (d) => (d.length >= 12 ? d : "55" + d);

const STATUS_ATENDIMENTO = {
  Novo: { rotulo: "Novo", cor: "var(--novo)" },
  AguardandoDocumentos: { rotulo: "Aguardando documentos", cor: "var(--docs)" },
  PropostaEnviada: { rotulo: "Proposta enviada", cor: "var(--proposta)" },
  ClienteFechado: { rotulo: "Cliente fechado", cor: "var(--fechado)" },
  NaoFechou: { rotulo: "Não fechou", cor: "var(--naofechou)" },
};
const TIPOS_COMPROMISSO = { Audiencia: "Audiência", Pericia: "Perícia", Reuniao: "Reunião", Retorno: "Retorno", Prazo: "Prazo", Outro: "Outro" };
const AREAS = ["Previdenciário", "Trabalhista", "Penal", "Cível", "Família", "Consumidor", "Tributário", "Empresarial", "Outra"];
const ORIGENS = ["Google", "Instagram", "Facebook", "Indicação", "WhatsApp", "Site", "Passou no escritório", "Outra"];
const STATUS_PROCESSO = {
  Ativo: "Ativo",
  AguardandoCliente: "Aguardando retorno do cliente",
  AguardandoParteContraria: "Aguardando a outra parte",
  Suspenso: "Suspenso",
  Arquivado: "Arquivado",
  Encerrado: "Encerrado",
};
const statusProcesso = (s) => STATUS_PROCESSO[s] ?? s;
/** Select de uma lista fixa; mantém um valor antigo que não esteja na lista. */
const opcoesLista = (lista, atual, vazio = "— selecione —") =>
  opcoes([...lista, ...(atual && !lista.includes(atual) ? [atual] : [])].map((x) => [x, x]), atual, vazio);

const pontoStatus = (s) => `<span class="ponto-status" style="background:${STATUS_ATENDIMENTO[s].cor}"></span>`;
const opcoes = (lista, atual, vazio) =>
  (vazio !== undefined ? `<option value="">${esc(vazio)}</option>` : "") +
  lista.map(([v, t]) => `<option value="${esc(v)}" ${String(v) === String(atual ?? "") ? "selected" : ""}>${esc(t)}</option>`).join("");

// ---------- avisos, diálogo e API ----------

const poucoMovimento = () => matchMedia("(prefers-reduced-motion: reduce)").matches;

/** Aviso no canto: empilha, some sozinho (com a barrinha do tempo) e fecha no ×. desfazer = função para voltar atrás. */
function aviso(msg, erro = false, desfazer = null) {
  const pilha = document.getElementById("aviso");
  pilha.hidden = false;
  const el = document.createElement("div");
  el.className = "toast" + (erro ? " erro" : "");
  el.setAttribute("role", erro ? "alert" : "status");
  const tempo = erro || desfazer ? 7000 : 3200;
  el.innerHTML = `<span class="icone">${erro ? "!" : "✓"}</span><span class="texto"></span>
    ${desfazer ? '<button type="button" class="desfazer">Desfazer</button>' : ""}
    <button type="button" class="fechar-toast" aria-label="Fechar">×</button><i class="tempo" style="animation-duration:${tempo}ms"></i>`;
  el.querySelector(".texto").textContent = msg;
  const tirar = () => {
    if (el.classList.contains("saindo")) return;
    el.classList.add("saindo");
    setTimeout(() => el.remove(), poucoMovimento() ? 0 : 220);
  };
  el.querySelector(".fechar-toast").onclick = tirar;
  el.querySelector(".desfazer")?.addEventListener("click", async () => {
    tirar();
    try { await desfazer(); } catch (err) { aviso(err.message, true); }
  });
  let t = setTimeout(tirar, tempo);
  el.onmouseenter = () => { clearTimeout(t); el.classList.add("parado"); };
  el.onmouseleave = () => { el.classList.remove("parado"); t = setTimeout(tirar, 1500); };
  pilha.appendChild(el);
  while (pilha.children.length > 4) pilha.firstElementChild.remove();
}

/** Balança um elemento (ex.: senha errada). */
function tremer(el) {
  if (!el || poucoMovimento()) return;
  el.classList.remove("tremer"); void el.offsetWidth; el.classList.add("tremer");
}

/** Pequena explosão de pontinhos dourados (tarefa concluída, pagamento lançado). */
function festejar(el) {
  if (!el || poucoMovimento()) return;
  const r = el.getBoundingClientRect();
  for (let i = 0; i < 10; i++) {
    const p = document.createElement("i");
    p.className = "faisca";
    const ang = (Math.PI * 2 * i) / 10, dist = 18 + Math.random() * 14;
    p.style.left = r.left + r.width / 2 + "px";
    p.style.top = r.top + r.height / 2 + "px";
    p.style.setProperty("--dx", Math.cos(ang) * dist + "px");
    p.style.setProperty("--dy", Math.sin(ang) * dist + "px");
    document.body.appendChild(p);
    setTimeout(() => p.remove(), 600);
  }
}

const dialogo = document.getElementById("dialogo");
// Fecha com uma saída suave em vez de sumir de uma vez.
const _fecharDialogo = dialogo.close.bind(dialogo);
dialogo.close = (valor) => {
  if (!dialogo.open || poucoMovimento()) return _fecharDialogo(valor);
  dialogo.classList.add("fechando");
  clearTimeout(dialogo._t);
  dialogo._t = setTimeout(() => { dialogo.classList.remove("fechando"); _fecharDialogo(valor); }, 160);
};
// Esc ou clique fora: se a pessoa já digitou algo, pergunta antes de jogar fora.
let _mexeu = false;
dialogo.addEventListener("input", (e) => { if (e.target.closest("form")) _mexeu = true; });
async function sairDoDialogo() {
  if (_mexeu && !(await confirmar("Descartar o que você preencheu?", "As alterações desta janela ainda não foram salvas.", { botao: "Descartar", perigo: true, cancelar: "Continuar preenchendo" }))) return;
  dialogo.close();
}
dialogo.addEventListener("cancel", (e) => { if (e.target !== dialogo) return; e.preventDefault(); sairDoDialogo(); });
dialogo.addEventListener("mousedown", (e) => {
  if (e.target !== dialogo) return;
  const r = dialogo.getBoundingClientRect();
  if (e.clientX < r.left || e.clientX > r.right || e.clientY < r.top || e.clientY > r.bottom) sairDoDialogo();
});
/** Abre um diálogo com o HTML dado; devolve o elemento para ligar os eventos. */
function abrirDialogo(html) {
  clearTimeout(dialogo._t);
  dialogo.classList.remove("fechando");
  if (dialogo.open) _fecharDialogo();
  dialogo.innerHTML = html;
  _mexeu = false;
  dialogo.showModal();
  dialogo.scrollTop = 0;
  dialogo.querySelectorAll("[data-fechar]").forEach((b) => (b.onclick = () => dialogo.close()));
  return dialogo;
}

/** Barrinha dourada no topo enquanto alguma chamada ao servidor está em andamento. */
let _emAndamento = 0;
function carregando(mais) {
  _emAndamento = Math.max(0, _emAndamento + mais);
  const barra = document.getElementById("carregando-topo");
  if (!barra) return;
  clearTimeout(carregando.t);
  if (_emAndamento > 0) carregando.t = setTimeout(() => barra.classList.add("ativa"), 150); // só se demorar
  else { barra.classList.remove("ativa"); }
}

async function api(url, opcoesFetch = {}) {
  carregando(+1);
  try { return await chamarApi(url, opcoesFetch); }
  finally { carregando(-1); }
}

async function chamarApi(url, opcoesFetch = {}) {
  const init = { ...opcoesFetch };
  if (init.body && !(init.body instanceof FormData)) {
    init.headers = { "Content-Type": "application/json" };
    init.body = JSON.stringify(init.body);
  }
  let r;
  try { r = await fetch(url, init); }
  catch {
    const e = new Error("Sem conexão com o sistema. Espere alguns segundos e tente de novo; se continuar, feche e abra o app.");
    e.semConexao = true;
    throw e;
  }
  if (r.status === 204) return null;
  const corpo = r.headers.get("content-type")?.includes("json") ? await r.json() : await r.text();
  if (!r.ok) {
    // Sessão expirou ou foi encerrada (senha trocada, usuário desativado): volta para o login.
    if (r.status === 401 && !url.startsWith("/api/auth/")) { telaLogin(); throw new Error("Sua sessão terminou. Entre de novo."); }
    if (r.status === 402) atualizarIndicadorIa();
    let msg = corpo?.detail || corpo?.title || "Erro " + r.status;
    if (r.status === 403 && !corpo?.detail) msg = "Seu perfil não tem permissão para esta ação.";
    if (r.status === 429 && !corpo?.detail) msg = "Muitas tentativas em pouco tempo. Aguarde um minuto.";
    if (corpo?.errors) msg = Object.values(corpo.errors).flat().join(" ");
    throw new Error(msg);
  }
  return corpo;
}

/** Lê o formulário; campos vazios viram null e campos com data-num viram número. */
function lerForm(form) {
  const dados = Object.fromEntries([...new FormData(form)].map(([k, v]) => [k, v === "" ? null : v]));
  form.querySelectorAll("[data-num]").forEach((el) => { if (dados[el.name] != null) dados[el.name] = +dados[el.name]; });
  return dados;
}

/** Liga o submit de um formulário a uma chamada; mostra o erro sem perder o que foi digitado. */
function aoEnviar(form, acao) {
  form.onsubmit = async (e) => {
    e.preventDefault();
    const botao = form.querySelector("button:not([type=button])");
    if (botao) { botao.disabled = true; botao.classList.add("carregando"); }
    try {
      await acao(lerForm(form));
      if (botao?.isConnected) { botao.classList.add("feito"); setTimeout(() => botao.classList.remove("feito"), 900); }
    }
    catch (err) { aviso(err.message, true); if (botao?.isConnected) tremer(botao); }
    finally { if (botao) { botao.disabled = false; botao.classList.remove("carregando"); } }
  };
}

let _equipe = null;
/** Equipe ativa (para os campos "Responsável"). */
async function equipe(recarregar = false) {
  if (!_equipe || recarregar) _equipe = await api("/api/equipe");
  return _equipe;
}
const opcoesEquipe = (lista, atual) => opcoes(lista.map((m) => [m.id, m.nome]), atual, "— ninguém —");

// Markdown simples e seguro (o texto é escapado antes).
function markdown(texto) {
  const linhas = esc(texto).split("\n");
  let html = "", lista = null;
  const inline = (s) => s
    .replace(/`([^`]+)`/g, "<code>$1</code>")
    .replace(/\*\*([^*]+)\*\*/g, "<strong>$1</strong>")
    .replace(/(^|[^*])\*([^*\n]+)\*/g, "$1<em>$2</em>")
    .replace(/(^|\s)_([^_\n]+)_(?=\s|$|[.,;:])/g, "$1<em>$2</em>");
  const fecha = () => { if (lista) { html += `</${lista}>`; lista = null; } };
  for (const l of linhas) {
    let m;
    if ((m = l.match(/^(#{1,4})\s+(.*)/))) { fecha(); html += `<h3>${inline(m[2])}</h3>`; }
    else if ((m = l.match(/^\s*[-*]\s+(.*)/))) { if (lista !== "ul") { fecha(); html += "<ul>"; lista = "ul"; } html += `<li>${inline(m[1])}</li>`; }
    else if ((m = l.match(/^\s*\d+[.)]\s+(.*)/))) { if (lista !== "ol") { fecha(); html += "<ol>"; lista = "ol"; } html += `<li>${inline(m[1])}</li>`; }
    else if (l.trim() === "") { fecha(); }
    else if (/^-{3,}$/.test(l.trim())) { fecha(); html += "<hr>"; }
    else { fecha(); html += `<p>${inline(l)}</p>`; }
  }
  fecha();
  return html;
}

// ---------- rotas ----------

const rotas = [];
/** Registra uma tela: o padrão casa com o hash (#/...) e os grupos viram parâmetros. */
const rota = (padrao, tela) => rotas.push([padrao, tela]);
// Voltar / avançar como no navegador. Cada tela visitada guarda a posição no histórico,
// para os botões ficarem apagados quando não há para onde ir.
let _posNav = 0, _maxNav = 0;
function marcarPosicao() {
  if (typeof history.state?.pos !== "number") {
    _maxNav = _posNav + 1;
    history.replaceState({ pos: _maxNav }, "");
  }
  _posNav = history.state.pos;
  document.getElementById("voltar").disabled = _posNav <= 1;
  document.getElementById("avancar").disabled = _posNav >= _maxNav;
}
function ligarNavegacao() {
  document.getElementById("voltar").onclick = () => history.back();
  document.getElementById("avancar").onclick = () => history.forward();
  window.addEventListener("hashchange", marcarPosicao);
  marcarPosicao();
  ligarMenuCelular();
}

/** No celular o menu fica escondido e abre por cima da tela pelo botão ☰. */
function ligarMenuCelular() {
  const botao = document.getElementById("abrir-menu");
  const alternar = (abrir) => {
    document.body.classList.toggle("menu-aberto", abrir);
    botao.setAttribute("aria-expanded", String(abrir));
  };
  botao.onclick = () => alternar(!document.body.classList.contains("menu-aberto"));
  document.getElementById("fundo-menu").onclick = () => alternar(false);
  // Escolheu uma tela (ou clicou em senha/sair): fecha o menu.
  document.querySelector(".menu").addEventListener("click", (e) => { if (e.target.closest("a, button")) alternar(false); });
  window.addEventListener("hashchange", () => alternar(false));
  document.addEventListener("keydown", (e) => { if (e.key === "Escape") alternar(false); });
}

const ESQUELETO = `<div class="esqueleto" style="width:240px;height:30px;margin-bottom:22px"></div>
  <div class="indicadores">${'<div class="esqueleto" style="height:78px"></div>'.repeat(4)}</div>
  <div class="esqueleto" style="height:260px"></div>`;

/** Cartões, fichas e linhas entram um depois do outro. */
function cascata(raiz) {
  if (poucoMovimento()) return;
  const itens = raiz.querySelectorAll(".indicador, .cartao, .agentes > *, .coluna, .dia, table tr:not(:first-child)");
  // Rápido de propósito: quem abre a mesma tela vinte vezes por dia não pode ficar esperando a animação.
  [...itens].slice(0, 14).forEach((el, i) => { el.style.setProperty("--i", i); el.classList.add("surge"); });
}

// Arquivo solto fora da área certa: o navegador abriria o PDF por cima do sistema.
for (const ev of ["dragover", "drop"]) window.addEventListener(ev, (e) => { if (e.dataTransfer?.types.includes("Files")) e.preventDefault(); });

/** Efeitos de toque que valem para o sistema todo (ligados uma vez só). */
function ligarEfeitos() {
  // Onda a partir do ponto do clique nos botões.
  document.addEventListener("pointerdown", (e) => {
    const b = e.target.closest("button:not(.olho):not(.fechar-toast), .botao, .chip");
    if (!b || b.disabled || poucoMovimento()) return;
    const r = b.getBoundingClientRect(), tam = Math.max(r.width, r.height) * 2;
    const onda = document.createElement("span");
    onda.className = "onda";
    onda.style.cssText = `width:${tam}px;height:${tam}px;left:${e.clientX - r.left - tam / 2}px;top:${e.clientY - r.top - tam / 2}px`;
    b.appendChild(onda);
    setTimeout(() => onda.remove(), 600);
  });
  // Luz que acompanha o mouse nos cartões clicáveis.
  document.addEventListener("pointermove", (e) => {
    const c = e.target.closest?.("a.indicador, .agentes .cartao, .ficha, .quem");
    if (!c) return;
    const r = c.getBoundingClientRect();
    c.style.setProperty("--mx", e.clientX - r.left + "px");
    c.style.setProperty("--my", e.clientY - r.top + "px");
  });
  // Marcou uma caixinha de lista (tarefa, documento recebido): faísca.
  document.addEventListener("change", (e) => {
    const c = e.target;
    if (c.type === "checkbox" && c.checked && c.closest(".lista-simples, .checklist")) festejar(c);
  });
}

/**
 * Rede de pontos ligados que se mexe devagar e reage ao mouse (fundo do login e faixa do Início).
 * Para sozinha quando o canvas sai da tela.
 */
function redeViva(canvas, { cor = "201,162,94", densidade = 9000 } = {}) {
  if (!canvas || poucoMovimento()) return;
  const ctx = canvas.getContext("2d");
  let pts = [], w = 0, h = 0, mouse = null;
  const medir = () => {
    const r = canvas.getBoundingClientRect(), dpr = devicePixelRatio || 1;
    w = r.width; h = r.height;
    canvas.width = w * dpr; canvas.height = h * dpr; ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
    const n = Math.min(90, Math.round((w * h) / densidade));
    pts = Array.from({ length: n }, () => ({ x: Math.random() * w, y: Math.random() * h, vx: (Math.random() - .5) * .35, vy: (Math.random() - .5) * .35 }));
  };
  const alvo = canvas.parentElement;
  alvo.addEventListener("pointermove", (e) => { const r = canvas.getBoundingClientRect(); mouse = { x: e.clientX - r.left, y: e.clientY - r.top }; });
  alvo.addEventListener("pointerleave", () => (mouse = null));
  const passo = () => {
    if (!canvas.isConnected) return; // trocou de tela
    ctx.clearRect(0, 0, w, h);
    for (const p of pts) {
      p.x += p.vx; p.y += p.vy;
      if (p.x < 0 || p.x > w) p.vx *= -1;
      if (p.y < 0 || p.y > h) p.vy *= -1;
      if (mouse) { const dx = mouse.x - p.x, dy = mouse.y - p.y, d = Math.hypot(dx, dy); if (d < 140) { p.x -= dx / d * .6; p.y -= dy / d * .6; } }
    }
    for (let i = 0; i < pts.length; i++) {
      const a = pts[i];
      for (let j = i + 1; j < pts.length; j++) {
        const b = pts[j], d = Math.hypot(a.x - b.x, a.y - b.y);
        if (d < 120) { ctx.strokeStyle = `rgba(${cor},${(1 - d / 120) * .35})`; ctx.lineWidth = 1; ctx.beginPath(); ctx.moveTo(a.x, a.y); ctx.lineTo(b.x, b.y); ctx.stroke(); }
      }
      ctx.fillStyle = `rgba(${cor},.7)`; ctx.beginPath(); ctx.arc(a.x, a.y, 1.6, 0, 7); ctx.fill();
    }
    requestAnimationFrame(passo);
  };
  medir();
  new ResizeObserver(medir).observe(canvas);
  requestAnimationFrame(passo);
}

/** Grupo de botões com um destaque que desliza até o escolhido. */
function pilulaDeslizante(grupo) {
  if (!grupo) return;
  grupo.classList.add("deslizante");
  const pilula = grupo.querySelector(".pilula") ?? grupo.insertAdjacentElement("afterbegin", Object.assign(document.createElement("span"), { className: "pilula" }));
  const mover = () => {
    const ativo = grupo.querySelector(".ativo");
    if (!ativo) { pilula.style.width = "0"; return; }
    pilula.style.width = ativo.offsetWidth + "px";
    pilula.style.transform = `translateX(${ativo.offsetLeft}px)`;
  };
  new MutationObserver(mover).observe(grupo, { subtree: true, attributes: true, attributeFilter: ["class"] });
  requestAnimationFrame(mover);
}

/** Troca o número com um pulinho (cálculos que mudam enquanto a pessoa digita). */
function pulsar(el) {
  if (!el || poucoMovimento()) return;
  el.classList.remove("pulso"); void el.offsetWidth; el.classList.add("pulso");
}

const parametro = (nome) => new URLSearchParams(location.hash.split("?")[1] ?? "").get(nome);

let _telaAtual = "";
async function rotear() {
  // Tela antiga que terminou de carregar depois da nova não pode mexer na posição nem na animação dela.
  const vez = (rotear.vez = (rotear.vez ?? 0) + 1);
  const hash = location.hash || "#/inicio";
  const caminho = hash.split("?")[0];
  const secao = caminho.split("/")[1];
  if (secao === "cobranca" && !temFinanceiro()) { location.hash = "#/inicio"; return; }
  document.querySelectorAll(".menu nav a").forEach((a) => {
    a.classList.toggle("ativo", a.dataset.secao === secao);
    if (a.dataset.secao === secao) a.setAttribute("aria-current", "page"); else a.removeAttribute("aria-current");
  });
  // Mesma tela sendo redesenhada (salvou, arrastou): sem animação de entrada e sem pular para o topo.
  const mesma = _telaAtual === hash;
  _telaAtual = hash;
  for (const [re, tela] of rotas) {
    const m = caminho.match(re);
    if (m) {
      if (!mesma) app.classList.remove("tela");
      // Tela que demora: mostra o "esqueleto" em vez de deixar a anterior parada.
      const esqueleto = mesma ? 0 : setTimeout(() => (app.innerHTML = ESQUELETO), 180);
      try { await tela(...m.slice(1)); }
      catch (e) {
        console.error(e);
        app.innerHTML = `<div class="cartao"><h2>Não foi possível abrir esta tela</h2><p>${esc(e.message)}</p>
          <button class="sec" onclick="rotear()">Tentar de novo</button></div>`;
      }
      clearTimeout(esqueleto);
      if (mesma || vez !== rotear.vez) return;
      void app.offsetWidth;
      app.classList.add("tela"); // entrada suave de cada tela
      cascata(app);
      window.scrollTo(0, 0);
      return;
    }
  }
  location.hash = "#/inicio";
}

// ---------- pesquisa rápida ----------

function ligarPesquisaRapida() {
  const campo = document.getElementById("busca-global");
  const caixa = document.getElementById("resultados-busca");
  let timer, ultima = "";

  const fechar = () => (caixa.hidden = true);
  const semAcento = (s) => s.normalize("NFD").replace(/[\u0300-\u036f]/g, "").toLowerCase();
  let acoes = [];
  /** Ações ("nova tarefa") e telas ("agenda") que combinam com o que foi digitado; sem nada digitado, as mais usadas. */
  const atalhos = (termo) => {
    const palavras = semAcento(termo).split(/\s+/).filter(Boolean);
    const combina = (texto) => palavras.every((p) => semAcento(texto).includes(p));
    acoes = NOVOS().filter(([, rotulo, , extra]) => combina(rotulo + " " + (extra ?? "")));
    const telas = [...document.querySelectorAll(".menu nav a:not([hidden])")].filter((a) => palavras.length && combina(a.textContent));
    const vistos = palavras.length ? [] : _recentes;
    return (vistos.length ? `<div class="grupo-busca">Vistos agora há pouco</div>${vistos.map((r) => `<a class="curto" href="#/${r.tipo}/${r.id}">${icone(r.tipo === "clientes" ? "cliente" : "processo")}${esc(r.nome)}</a>`).join("")}` : "")
      + (acoes.length ? `<div class="grupo-busca">Criar</div>${acoes.map(([ico, rotulo], i) => `<a class="curto" href="#" data-acao="${i}">${icone(ico)}${rotulo}</a>`).join("")}` : "")
      + (telas.length ? `<div class="grupo-busca">Abrir</div>${telas.map((a) => `<a class="curto" href="${a.getAttribute("href")}">${a.querySelector("svg").outerHTML.replace("<svg", '<svg class="ico"')}${esc(a.textContent.trim())}</a>`).join("")}` : "");
  };
  const mostrarAtalhosDaBusca = () => { ultima = ""; caixa.innerHTML = atalhos(""); caixa.hidden = false; };
  /** Destaca no resultado o pedaço que a pessoa digitou. */
  const destacar = (texto) => {
    const i = semAcento(texto).indexOf(semAcento(ultima));
    return i < 0 || semAcento(texto).length !== texto.length ? esc(texto) : esc(texto.slice(0, i)) + "<mark>" + esc(texto.slice(i, i + ultima.length)) + "</mark>" + esc(texto.slice(i + ultima.length));
  };
  const renderizar = (r) => {
    const partes = [];
    if (r.clientes.length) {
      partes.push(`<div class="grupo-busca">Clientes</div>`);
      partes.push(...r.clientes.map((c) => `
        <a href="#/clientes/${c.id}">
          <div class="nome">${destacar(c.nome)}</div>
          <div class="detalhe">${[foneFmt(c.whatsApp || c.telefone), docFmt(c.cpfCnpj)].filter(Boolean).map(esc).join(" · ") || "sem telefone"}</div>
          ${c.processos.length ? `<div class="detalhe">Processos: ${c.processos.map((p) => esc(p.titulo + (p.numero ? ` (${p.numero})` : ""))).join("; ")}</div>` : ""}
          ${c.observacoes ? `<div class="detalhe">Obs.: ${esc(c.observacoes)}</div>` : ""}
          ${c.ultimaAnotacao ? `<div class="detalhe">Última anotação: “${esc(c.ultimaAnotacao.slice(0, 140))}”</div>` : ""}
        </a>`));
    }
    if (r.atendimentos.length) {
      partes.push(`<div class="grupo-busca">Atendimentos</div>`);
      partes.push(...r.atendimentos.map((a) => `
        <a href="#/atendimentos?abrir=${a.id}">
          <div class="nome">${pontoStatus(a.status)}${destacar(a.nome)}</div>
          <div class="detalhe">${[STATUS_ATENDIMENTO[a.status].rotulo, a.area, foneFmt(a.telefone)].filter(Boolean).map(esc).join(" · ")}</div>
        </a>`));
    }
    if (r.processos.length) {
      partes.push(`<div class="grupo-busca">Processos</div>`);
      partes.push(...r.processos.map((p) => `
        <a href="#/processos/${p.id}">
          <div class="nome">${destacar(p.titulo)}</div>
          <div class="detalhe">${[p.numero, p.clienteNome].filter(Boolean).map(esc).join(" · ")}</div>
        </a>`));
    }
    caixa.innerHTML = partes.join("") + atalhos(ultima) || `<div class="vazio">Nada encontrado para “${esc(ultima)}”.</div>`;
    caixa.hidden = false;
  };

  campo.oninput = () => {
    clearTimeout(timer);
    const termo = campo.value.trim();
    if (termo.length < 2) return mostrarAtalhosDaBusca();
    timer = setTimeout(async () => {
      ultima = termo;
      try {
        const r = await api(`/api/busca?q=${encodeURIComponent(termo)}`);
        if (campo.value.trim() === termo) renderizar(r);
      } catch (err) { aviso(err.message, true); }
    }, 200);
  };
  campo.onkeydown = (e) => {
    const links = [...caixa.querySelectorAll("a")];
    const atual = links.findIndex((a) => a.classList.contains("foco"));
    if (e.key === "Escape") { fechar(); campo.blur(); }
    else if (e.key === "ArrowDown" || e.key === "ArrowUp") {
      e.preventDefault();
      if (!links.length) return;
      links.forEach((a) => a.classList.remove("foco"));
      const prox = e.key === "ArrowDown" ? Math.min(atual + 1, links.length - 1) : Math.max(atual - 1, 0);
      links[prox].classList.add("foco");
      links[prox].scrollIntoView({ block: "nearest" });
    } else if (e.key === "Enter") {
      const alvo = links[atual >= 0 ? atual : 0];
      if (alvo) { e.preventDefault(); campo.blur(); alvo.click(); }
    }
  };
  caixa.onclick = (e) => {
    const a = e.target.closest("a");
    if (!a) return;
    fechar(); campo.value = "";
    if (a.dataset.acao) { e.preventDefault(); acoes[+a.dataset.acao][2](); }
  };
  campo.onfocus = () => { if (campo.value.trim().length >= 2 && caixa.innerHTML) caixa.hidden = false; else mostrarAtalhosDaBusca(); };
  document.addEventListener("click", (e) => { if (!e.target.closest(".busca-global")) fechar(); });
  // Atalhos: Ctrl+K em qualquer lugar, ou "/" fora de um campo, focam a pesquisa.
  document.addEventListener("keydown", (e) => {
    const ctrlK = (e.ctrlKey || e.metaKey) && e.key.toLowerCase() === "k";
    if (!sessao || document.querySelector("dialog[open]")) return;
    if (ctrlK || (e.key === "/" && !["INPUT", "TEXTAREA", "SELECT"].includes(document.activeElement.tagName))) {
      e.preventDefault(); campo.focus(); campo.select();
    }
  });
}

// ---------- arrastar e soltar (quadros) ----------

/**
 * Liga arrastar e soltar entre colunas. Cada coluna tem data-coluna; cada ficha, data-id.
 * aoSoltar(id, coluna, posicao) é chamado ao soltar.
 */
function ligarQuadro(raiz, aoSoltar) {
  let arrastada = null;
  raiz.querySelectorAll(".ficha[draggable]").forEach((f) => {
    f.ondragstart = (e) => { arrastada = f; f.classList.add("arrastando"); e.dataTransfer.effectAllowed = "move"; };
    f.ondragend = () => { f.classList.remove("arrastando"); raiz.querySelectorAll(".coluna").forEach((c) => c.classList.remove("alvo")); };
  });
  raiz.querySelectorAll(".coluna").forEach((col) => {
    col.ondragover = (e) => {
      if (!arrastada) return;
      e.preventDefault();
      col.classList.add("alvo");
      const depois = [...col.querySelectorAll(".ficha:not(.arrastando)")].find((f) => e.clientY < f.getBoundingClientRect().top + f.offsetHeight / 2);
      const lista = col.querySelector(".fichas");
      if (depois) lista.insertBefore(arrastada, depois); else lista.appendChild(arrastada);
    };
    col.ondragleave = (e) => { if (!col.contains(e.relatedTarget)) col.classList.remove("alvo"); };
    col.ondrop = async (e) => {
      e.preventDefault();
      if (!arrastada) return;
      const posicao = [...col.querySelectorAll(".ficha")].indexOf(arrastada);
      const id = +arrastada.dataset.id;
      arrastada = null;
      const solta = raiz.querySelector(`.ficha[data-id="${id}"]`);
      solta?.classList.add("pousou");
      setTimeout(() => solta?.classList.remove("pousou"), 400);
      try { await aoSoltar(id, col.dataset.coluna, posicao); }
      catch (err) { aviso(err.message, true); }
    };
  });
}

// ---------- início ----------

let _ligado = false;
/** Abre o sistema depois do login: menu conforme o perfil, indicador de IA e a tela pedida. */
function entrarNoSistema(usuario) {
  sessao = usuario;
  document.body.classList.remove("sem-sessao");
  document.body.dataset.perfil = usuario.perfil;
  document.querySelectorAll("[data-perfis]").forEach((el) => (el.hidden = !el.dataset.perfis.split(",").includes(usuario.perfil)));
  document.querySelectorAll("[data-financeiro]").forEach((el) => (el.hidden = !temFinanceiro()));
  const iniciais = usuario.nome.split(/\s+/).filter(Boolean).map((p) => p[0]).filter((_, i, l) => i === 0 || i === l.length - 1).join("").toUpperCase();
  document.getElementById("usuario-menu").innerHTML = `
    <div class="avatar" aria-hidden="true">${esc(iniciais)}</div>
    <div style="min-width:0"><div class="nome">${esc(usuario.nome)}</div>
    <div class="pequeno">${esc(PERFIS[usuario.perfil] ?? usuario.perfil)} · <a href="#" id="trocar-senha">senha</a> · <a href="#" id="sair">sair</a></div></div>`;
  document.getElementById("sair").onclick = async (e) => {
    e.preventDefault();
    await api("/api/auth/sair", { method: "POST" }).catch(() => {});
    sessao = null; _equipe = null; _recentes = []; _telaAtual = ""; telaLogin();
  };
  document.getElementById("trocar-senha").onclick = (e) => { e.preventDefault(); dialogoTrocarSenha(); };
  if (!_ligado) {
    window.addEventListener("hashchange", () => sessao && rotear());
    ligarPesquisaRapida();
    ligarNavegacao();
    ligarEfeitos();
    ligarNovo();
    _ligado = true;
  }
  // Tela aberta antes (ex.: de outro usuário) que este perfil não acessa: vai para o Início.
  _telaAtual = "";
  const secao = (location.hash || "#/inicio").split("?")[0].split("/")[1];
  if (document.querySelector(`.menu nav a[data-secao="${secao}"]`)?.hidden) location.hash = "#/inicio";
  atualizarIndicadorIa();
  rotear();
}

async function iniciar() {
  if (!location.protocol.startsWith("http")) {
    app.innerHTML = `<div class="cartao"><h2>Abra o sistema pelo endereço do servidor</h2>
      <p>Este arquivo não funciona aberto direto do disco. Abra pelo atalho <strong>Sistema do Escritório</strong>.</p></div>`;
    return;
  }
  try {
    const s = await api("/api/auth/situacao");
    nomeEscritorio = s.escritorio;
    if (s.precisaConfigurar) telaPrimeiroAcesso();
    else if (!s.usuario) telaLogin();
    else if (s.usuario.trocarSenha) telaSenhaObrigatoria(s.usuario);
    else entrarNoSistema(s.usuario);
  } catch (e) {
    // O servidor ainda está subindo (ou caiu): tenta de novo sozinho em vez de pedir para a pessoa recarregar.
    if (e.semConexao) {
      app.innerHTML = `<div class="acesso"><img src="img/logo.svg" alt="" class="acesso-logo"><p>Abrindo o sistema…</p>
        <span class="pontos"><i></i><i></i><i></i></span></div>`;
      return setTimeout(iniciar, 2000);
    }
    app.innerHTML = `<div class="cartao"><h2>Não foi possível abrir o sistema</h2><p>${esc(e.message)}</p>
      <button class="sec" onclick="iniciar()">Tentar de novo</button></div>`;
  }
}
