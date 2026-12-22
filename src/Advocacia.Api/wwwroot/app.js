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

function aviso(msg, erro = false) {
  const el = document.getElementById("aviso");
  el.textContent = msg;
  el.className = "aviso" + (erro ? " erro" : "");
  el.hidden = true;
  void el.offsetWidth; // reinicia a animação de entrada
  el.hidden = false;
  clearTimeout(aviso.t);
  aviso.t = setTimeout(() => (el.hidden = true), erro ? 7000 : 3000);
}

const dialogo = document.getElementById("dialogo");
/** Abre um diálogo com o HTML dado; devolve o elemento para ligar os eventos. */
function abrirDialogo(html) {
  dialogo.innerHTML = html;
  dialogo.showModal();
  dialogo.querySelectorAll("[data-fechar]").forEach((b) => (b.onclick = () => dialogo.close()));
  return dialogo;
}

async function api(url, opcoesFetch = {}) {
  const init = { ...opcoesFetch };
  if (init.body && !(init.body instanceof FormData)) {
    init.headers = { "Content-Type": "application/json" };
    init.body = JSON.stringify(init.body);
  }
  let r;
  try { r = await fetch(url, init); }
  catch {
    throw new Error("Sem conexão com o servidor. Confira se o sistema está rodando (dotnet run) e abra http://localhost:5210.");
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
    if (botao) botao.disabled = true;
    try { await acao(lerForm(form)); }
    catch (err) { aviso(err.message, true); }
    finally { if (botao) botao.disabled = false; }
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

const parametro = (nome) => new URLSearchParams(location.hash.split("?")[1] ?? "").get(nome);

async function rotear() {
  const hash = location.hash || "#/inicio";
  const caminho = hash.split("?")[0];
  const secao = caminho.split("/")[1];
  if (secao === "cobranca" && !temFinanceiro()) { location.hash = "#/inicio"; return; }
  document.querySelectorAll(".menu nav a").forEach((a) => a.classList.toggle("ativo", a.dataset.secao === secao));
  for (const [re, tela] of rotas) {
    const m = caminho.match(re);
    if (m) {
      app.classList.remove("tela");
      try { await tela(...m.slice(1)); }
      catch (e) {
        console.error(e);
        app.innerHTML = `<div class="cartao"><h2>Não foi possível abrir esta tela</h2><p>${esc(e.message)}</p>
          <button class="sec" onclick="rotear()">Tentar de novo</button></div>`;
      }
      void app.offsetWidth;
      app.classList.add("tela"); // entrada suave de cada tela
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
  const renderizar = (r) => {
    const partes = [];
    if (r.clientes.length) {
      partes.push(`<div class="grupo-busca">Clientes</div>`);
      partes.push(...r.clientes.map((c) => `
        <a href="#/clientes/${c.id}">
          <div class="nome">${esc(c.nome)}</div>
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
          <div class="nome">${pontoStatus(a.status)}${esc(a.nome)}</div>
          <div class="detalhe">${[STATUS_ATENDIMENTO[a.status].rotulo, a.area, foneFmt(a.telefone)].filter(Boolean).map(esc).join(" · ")}</div>
        </a>`));
    }
    if (r.processos.length) {
      partes.push(`<div class="grupo-busca">Processos</div>`);
      partes.push(...r.processos.map((p) => `
        <a href="#/processos/${p.id}">
          <div class="nome">${esc(p.titulo)}</div>
          <div class="detalhe">${[p.numero, p.clienteNome].filter(Boolean).map(esc).join(" · ")}</div>
        </a>`));
    }
    caixa.innerHTML = partes.length ? partes.join("") : `<div class="vazio">Nada encontrado para “${esc(ultima)}”.</div>`;
    caixa.hidden = false;
  };

  campo.oninput = () => {
    clearTimeout(timer);
    const termo = campo.value.trim();
    if (termo.length < 2) return fechar();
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
      if (alvo) { location.hash = alvo.getAttribute("href"); fechar(); campo.value = ""; }
    }
  };
  caixa.onclick = (e) => { if (e.target.closest("a")) { fechar(); campo.value = ""; } };
  campo.onfocus = () => { if (campo.value.trim().length >= 2 && caixa.innerHTML) caixa.hidden = false; };
  document.addEventListener("click", (e) => { if (!e.target.closest(".busca-global")) fechar(); });
  // Atalhos: Ctrl+K em qualquer lugar, ou "/" fora de um campo, focam a pesquisa.
  document.addEventListener("keydown", (e) => {
    const ctrlK = (e.ctrlKey || e.metaKey) && e.key.toLowerCase() === "k";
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
    sessao = null; _equipe = null; telaLogin();
  };
  document.getElementById("trocar-senha").onclick = (e) => { e.preventDefault(); dialogoTrocarSenha(); };
  if (!_ligado) {
    window.addEventListener("hashchange", () => sessao && rotear());
    ligarPesquisaRapida();
    ligarNavegacao();
    _ligado = true;
  }
  // Tela aberta antes (ex.: de outro usuário) que este perfil não acessa: vai para o Início.
  const secao = (location.hash || "#/inicio").split("?")[0].split("/")[1];
  if (document.querySelector(`.menu nav a[data-secao="${secao}"]`)?.hidden) location.hash = "#/inicio";
  atualizarIndicadorIa();
  rotear();
}

async function iniciar() {
  if (!location.protocol.startsWith("http")) {
    app.innerHTML = `<div class="cartao"><h2>Abra o sistema pelo endereço do servidor</h2>
      <p>Este arquivo não funciona aberto direto do disco. Rode <code>dotnet run --project src/Advocacia.Api</code>
      e abra <strong>http://localhost:5210</strong> no navegador.</p></div>`;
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
    app.innerHTML = `<div class="cartao"><h2>Não foi possível abrir o sistema</h2><p>${esc(e.message)}</p></div>`;
  }
}
