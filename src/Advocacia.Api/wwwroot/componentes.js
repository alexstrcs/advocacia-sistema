// Peças usadas por todas as telas: ícones, confirmação, máscaras, escolha de cliente, "+ Novo", atalhos e cálculo de prazo.
"use strict";

// ---------- ícones e iniciais ----------

const ICONES = {
  cliente: '<circle cx="12" cy="8" r="4"/><path d="M4 21c0-4 3.5-6 8-6s8 2 8 6"/>',
  atendimento: '<path d="M21 12a8 8 0 0 1-11.6 7.1L4 20l1-4.6A8 8 0 1 1 21 12z"/>',
  agenda: '<rect x="3" y="5" width="18" height="16" rx="2"/><path d="M3 10h18M8 3v4M16 3v4"/>',
  tarefa: '<path d="M9 11l3 3 8-8"/><path d="M20 12v7a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V6a2 2 0 0 1 2-2h11"/>',
  processo: '<path d="M12 3v18M5 7h14M5 7l-3 7a4 4 0 0 0 6 0zM19 7l-3 7a4 4 0 0 0 6 0zM8 21h8"/>',
  cobranca: '<rect x="2" y="6" width="20" height="13" rx="2"/><circle cx="12" cy="12.5" r="2.5"/><path d="M6 10v5M18 10v5"/>',
  prazo: '<circle cx="12" cy="13" r="8"/><path d="M12 9v4l3 2M9 2h6"/>',
  ia: '<path d="M12 3l1.8 4.7L18.5 9.5l-4.7 1.8L12 16l-1.8-4.7L5.5 9.5l4.7-1.8zM19 15l.8 2.2L22 18l-2.2.8L19 21l-.8-2.2L16 18l2.2-.8z"/>',
  casa: '<path d="M3 11l9-7 9 7v9a1 1 0 0 1-1 1h-5v-6H9v6H4a1 1 0 0 1-1-1z"/>',
  fone: '<path d="M5 3h4l2 5-2.5 1.5a11 11 0 0 0 6 6L16 13l5 2v4a2 2 0 0 1-2 2A16 16 0 0 1 3 5a2 2 0 0 1 2-2z"/>',
  email: '<rect x="3" y="5" width="18" height="14" rx="2"/><path d="M3 7l9 6 9-6"/>',
  documento: '<path d="M14 3H6a1 1 0 0 0-1 1v16a1 1 0 0 0 1 1h12a1 1 0 0 0 1-1V8z"/><path d="M14 3v5h5M9 13h6M9 17h6"/>',
  enviar: '<path d="M12 16V4M7 9l5-5 5 5M4 20h16"/>',
  editar: '<path d="M4 20h4L19 9l-4-4L4 16zM13 7l4 4"/>',
  copiar: '<rect x="9" y="9" width="11" height="11" rx="2"/><path d="M5 15V5a1 1 0 0 1 1-1h9"/>',
  local: '<path d="M12 21s7-6 7-11a7 7 0 1 0-14 0c0 5 7 11 7 11z"/><circle cx="12" cy="10" r="2.5"/>',
  relogio: '<circle cx="12" cy="12" r="9"/><path d="M12 7v5l3 2"/>',
};
const icone = (nome) => `<svg class="ico" viewBox="0 0 24 24" aria-hidden="true">${ICONES[nome] ?? ""}</svg>`;

const iniciaisDe = (nome) => {
  const p = String(nome ?? "").split(/\s+/).filter((x) => /^[\p{L}]/u.test(x) && !/^(d[aeo]s?|e)$/i.test(x));
  return ((p[0]?.[0] ?? "?") + (p.length > 1 ? p.at(-1)[0] : "")).toUpperCase();
};
/** Bolinha com as iniciais; a cor é sempre a mesma para o mesmo nome. */
function avatar(nome, classe = "") {
  let h = 0;
  for (const c of String(nome ?? "")) h = (h * 31 + c.charCodeAt(0)) >>> 0;
  return `<span class="bola tom${h % 6} ${classe}" aria-hidden="true">${esc(iniciaisDe(nome))}</span>`;
}
const pessoa = (nome) => (nome ? `<span class="pessoa" title="Responsável: ${esc(nome)}">${avatar(nome, "mini")}${esc(nome)}</span>` : "");

/** "hoje", "amanhã", "em 3 dias", "há 2 dias" a partir de AAAA-MM-DD (ou data e hora). */
function distancia(iso) {
  const d = Math.round((new Date(iso.slice(0, 10) + "T00:00") - new Date(hojeIso() + "T00:00")) / 864e5);
  return d === 0 ? "hoje" : d === 1 ? "amanhã" : d === -1 ? "ontem" : d > 0 ? `em ${d} dias` : `há ${-d} dias`;
}

/** Tela sem nada ainda: explica e oferece o próximo passo. */
const telaVazia = (ico, titulo, texto, botao = "") =>
  `<div class="cartao nada">${icone(ico)}<strong>${titulo}</strong><p>${texto}</p>${botao}</div>`;

// ---------- confirmação ----------

/** Pergunta antes de algo importante. Fica por cima de um diálogo já aberto. Devolve true ou false. */
function confirmar(titulo, texto = "", { botao = "Confirmar", perigo = false, cancelar = "Cancelar" } = {}) {
  return new Promise((resolver) => {
    const d = document.createElement("dialog");
    d.className = "confirma";
    d.innerHTML = `<h2>${esc(titulo)}</h2>${texto ? `<p>${esc(texto)}</p>` : ""}
      <div class="barra"><button type="button" class="sec" data-r="0">${esc(cancelar)}</button>
        <button type="button" class="${perigo ? "perigo-cheio" : ""}" data-r="1">${esc(botao)}</button></div>`;
    document.body.appendChild(d);
    const responder = (r) => { d.close(); d.remove(); resolver(r); };
    d.addEventListener("cancel", (e) => { e.preventDefault(); responder(false); });
    d.onclick = (e) => { const b = e.target.closest("[data-r]"); if (b) responder(b.dataset.r === "1"); else if (e.target === d) responder(false); };
    d.showModal();
    // No que apaga, o foco começa no "Cancelar": um Enter distraído não apaga nada.
    d.querySelector(`[data-r="${perigo ? 0 : 1}"]`).focus();
  });
}
const confirmarExclusao = (oQue, texto = "Não dá para desfazer.") => confirmar(`Excluir ${oQue}?`, texto, { botao: "Excluir", perigo: true });

// ---------- máscaras (telefone, CPF/CNPJ, nº do processo) ----------

const soDigitos = (s) => String(s ?? "").replace(/\D/g, "");
const MASCARAS = {
  fone: (v) => {
    // Colado do WhatsApp com +55: tira o código do país.
    let n = soDigitos(v); if (n.length > 11 && n.startsWith("55")) n = n.slice(2);
    n = n.slice(0, 11);
    if (n.length <= 2) return n;
    const meio = n.length > 10 ? 7 : 6;
    return `(${n.slice(0, 2)}) ${n.slice(2, meio)}${n.length > meio ? "-" + n.slice(meio) : ""}`;
  },
  doc: (v) => {
    const n = soDigitos(v).slice(0, 14);
    const partes = (cortes, sinais) => cortes.map(([a, b], i) => { const t = n.slice(a, b); return t && sinais[i] + t; }).join("");
    return n.length <= 11 ? partes([[0, 3], [3, 6], [6, 9], [9, 11]], ["", ".", ".", "-"])
      : partes([[0, 2], [2, 5], [5, 8], [8, 12], [12, 14]], ["", ".", ".", "/", "-"]);
  },
  cnj: (v) => {
    const n = soDigitos(v).slice(0, 20);
    const p = [n.slice(0, 7), n.slice(7, 9), n.slice(9, 13), n.slice(13, 14), n.slice(14, 16), n.slice(16, 20)];
    return p[0] + (p[1] && "-" + p[1]) + (p[2] && "." + p[2]) + (p[3] && "." + p[3]) + (p[4] && "." + p[4]) + (p[5] && "." + p[5]);
  },
};
document.addEventListener("input", (e) => {
  const campo = e.target, mascara = MASCARAS[campo.dataset?.mascara];
  // Só mexe quando a pessoa digita no fim: corrigir um número no meio não faz o cursor pular.
  if (!mascara || campo.selectionStart !== campo.value.length) return;
  if (e.inputType?.startsWith("delete")) return;
  // Números antigos ou de outro formato (com letras, ramal) ficam como a pessoa escreveu.
  if (/[^\d\s().\-/+]/.test(campo.value)) return;
  campo.value = mascara(campo.value);
});

// ---------- escolha em botões ----------

/** Opções lado a lado no lugar de uma lista que precisa abrir. lista = [[valor, rótulo, cor?]]. */
const escolha = (nome, lista, atual) => `<span class="escolha" role="radiogroup">${lista.map(([v, t, cor]) => `
  <label class="op"${cor ? ` style="--cor:${cor}"` : ""}><input type="radio" name="${nome}" value="${esc(v)}" ${String(v) === String(atual ?? "") ? "checked" : ""}>
    <span>${cor ? "<i></i>" : ""}${esc(t)}</span></label>`).join("")}</span>`;

// ---------- escolher cliente digitando ----------

let _recentes = []; // clientes e processos abertos nesta sessão (só na memória, nada fica gravado no computador)
function lembrarVisto(tipo, id, nome) {
  _recentes = [{ tipo, id, nome }, ..._recentes.filter((r) => r.tipo !== tipo || r.id !== id)].slice(0, 6);
}

/**
 * Campo "Cliente": digita um pedaço do nome, CPF ou telefone e escolhe. Quem não existe pode ser cadastrado ali mesmo.
 * O id vai num campo escondido "clienteId".
 */
async function campoCliente(id, nome, obrigatorio = false) {
  if (id && !nome) nome = (await api(`/api/clientes/${id}`)).nome;
  return `<span class="combo"><input type="hidden" name="clienteId" data-num value="${id ?? ""}">
    <input class="combo-texto" type="text" autocomplete="off" spellcheck="false" role="combobox" aria-expanded="false" value="${esc(nome ?? "")}" data-nome="${esc(nome ?? "")}"
      placeholder="${obrigatorio ? "Digite o nome do cliente" : "Digite o nome (ou deixe vazio)"}" ${obrigatorio ? "required" : ""}>
    <button type="button" class="combo-limpar" title="Tirar o cliente" aria-label="Tirar o cliente" tabindex="-1">×</button>
    <span class="combo-lista" popover="manual"></span></span>`;
}

const combo = {
  partes: (el) => { const c = el.closest(".combo"); return { c, id: c.querySelector("[name=clienteId]"), texto: c.querySelector(".combo-texto"), lista: c.querySelector(".combo-lista") }; },
  escolher(el, id, nome) {
    const p = combo.partes(el);
    p.id.value = id ?? ""; p.texto.value = nome ?? ""; p.texto.dataset.nome = nome ?? "";
    p.texto.setCustomValidity("");
    combo.fechar(p);
    p.id.dispatchEvent(new Event("change", { bubbles: true }));
  },
  fechar(p) { if (p.lista.matches(":popover-open")) p.lista.hidePopover(); p.texto.setAttribute("aria-expanded", "false"); },
  async abrir(el) {
    const p = combo.partes(el), termo = p.texto.value.trim();
    const busca = termo === p.texto.dataset.nome ? "" : termo;
    const vez = (combo.vez = (combo.vez ?? 0) + 1);
    let itens;
    try { itens = (await api(`/api/clientes?tamanho=8&busca=${encodeURIComponent(busca)}`)).itens; }
    catch (err) { return aviso(err.message, true); }
    if (vez !== combo.vez || document.activeElement !== p.texto) return;
    const existe = itens.some((c) => c.nome.toLowerCase() === busca.toLowerCase());
    p.lista.innerHTML = itens.map((c) => `<button type="button" tabindex="-1" data-id="${c.id}" data-nome="${esc(c.nome)}">${avatar(c.nome, "mini")}
        <span><b>${esc(c.nome)}</b><small>${[foneFmt(c.whatsApp || c.telefone), docFmt(c.cpfCnpj)].filter(Boolean).map(esc).join(" · ")}</small></span></button>`).join("")
      + (busca.length > 2 && !existe ? `<button type="button" tabindex="-1" class="combo-novo" data-novo="${esc(busca)}">+ Cadastrar “${esc(busca)}” como cliente</button>` : "")
      || `<span class="vazio">Nenhum cliente encontrado.</span>`;
    if (!p.lista.matches(":popover-open")) p.lista.showPopover();
    const r = p.texto.getBoundingClientRect(), alto = p.lista.offsetHeight;
    const cabe = r.bottom + 4 + alto <= innerHeight;
    Object.assign(p.lista.style, { left: r.left + "px", width: r.width + "px", top: (cabe ? r.bottom + 4 : Math.max(8, r.top - alto - 4)) + "px" });
    p.texto.setAttribute("aria-expanded", "true");
    p.lista.querySelector("button")?.classList.add("foco");
  },
};
document.addEventListener("input", (e) => {
  if (!e.target.matches?.(".combo-texto")) return;
  const p = combo.partes(e.target);
  p.id.value = "";
  // Texto digitado sem escolher ninguém não pode ser salvo como se fosse um cliente.
  p.texto.setCustomValidity(p.texto.value.trim() ? "Escolha o cliente na lista (ou apague o campo)." : "");
  if (!p.texto.value.trim()) { p.texto.dataset.nome = ""; p.id.dispatchEvent(new Event("change", { bubbles: true })); }
  clearTimeout(combo.t);
  combo.t = setTimeout(() => combo.abrir(e.target), 160);
});
document.addEventListener("focusin", (e) => { if (e.target.matches?.(".combo-texto")) { e.target.select(); combo.abrir(e.target); } });
document.addEventListener("focusout", (e) => { if (e.target.matches?.(".combo-texto")) combo.fechar(combo.partes(e.target)); });
document.addEventListener("keydown", (e) => {
  if (!e.target.matches?.(".combo-texto")) return;
  const p = combo.partes(e.target);
  if (!p.lista.matches(":popover-open")) { if (e.key === "ArrowDown") combo.abrir(e.target); return; }
  const itens = [...p.lista.querySelectorAll("button")], atual = itens.findIndex((b) => b.classList.contains("foco"));
  if (e.key === "ArrowDown" || e.key === "ArrowUp") {
    e.preventDefault();
    itens[atual]?.classList.remove("foco");
    const prox = itens[Math.max(0, Math.min(itens.length - 1, atual + (e.key === "ArrowDown" ? 1 : -1)))];
    prox?.classList.add("foco"); prox?.scrollIntoView({ block: "nearest" });
  } else if (e.key === "Enter") { e.preventDefault(); itens[atual]?.dispatchEvent(new MouseEvent("mousedown", { bubbles: true, cancelable: true })); }
  else if (e.key === "Escape") { e.preventDefault(); e.stopPropagation(); combo.fechar(p); }
}, true);
document.addEventListener("mousedown", async (e) => {
  const limpar = e.target.closest?.(".combo-limpar");
  if (limpar) { e.preventDefault(); return combo.escolher(limpar, null, ""); }
  if (!e.target.closest?.(".combo-lista")) return;
  e.preventDefault(); // não tira o foco do campo antes de escolher
  const b = e.target.closest("button");
  if (!b) return;
  if (!b.dataset.novo) return combo.escolher(b, b.dataset.id, b.dataset.nome);
  if (b.disabled) return;
  b.disabled = true;
  try {
    const c = await api("/api/clientes", { method: "POST", body: { nome: b.dataset.novo } });
    combo.escolher(b, c.id, c.nome);
    aviso(`${c.nome} cadastrado. Complete os dados depois, na ficha do cliente.`);
  } catch (err) { b.disabled = false; aviso(err.message, true); }
});

// ---------- + Novo, telas e pesquisa ----------

/** Tudo que se cria no sistema, de qualquer tela. */
const NOVOS = () => [
  ["cliente", "Novo cliente", () => (location.hash = "#/clientes/novo"), "cadastrar pessoa"],
  ["atendimento", "Novo atendimento", () => editarAtendimento(null), "contato lead"],
  ["agenda", "Novo compromisso", () => editarCompromisso(null, () => rotear()), "audiência reunião perícia marcar agenda"],
  ["tarefa", "Nova tarefa", () => editarTarefa(null, () => rotear()), "lembrar fazer"],
  ["processo", "Novo processo", () => (location.hash = "#/processos/novo"), "ação"],
  ...(temFinanceiro() ? [["cobranca", "Nova cobrança", () => editarCobranca(null, (c) => (location.hash = `#/cobranca/${c.id}`)), "honorários parcela"]] : []),
  ["prazo", "Calcular prazo", () => calcularPrazo(), "dias úteis contar vencimento"],
];

function ligarNovo() {
  const botao = document.getElementById("botao-novo"), menu = document.getElementById("menu-novo");
  const abrir = () => {
    menu.innerHTML = NOVOS().map(([ico, rotulo], i) => `<button type="button" role="menuitem" data-novo="${i}" style="--i:${i}">${icone(ico)}${rotulo}</button>`).join("");
    menu.hidden = false; botao.setAttribute("aria-expanded", "true");
    menu.querySelector("button").focus();
  };
  const fechar = () => { menu.hidden = true; botao.setAttribute("aria-expanded", "false"); };
  botao.onclick = () => (menu.hidden ? abrir() : fechar());
  menu.onclick = (e) => { const b = e.target.closest("[data-novo]"); if (b) { fechar(); NOVOS()[+b.dataset.novo][2](); } };
  menu.onkeydown = (e) => {
    const itens = [...menu.querySelectorAll("button")], i = itens.indexOf(document.activeElement);
    if (e.key === "ArrowDown") { e.preventDefault(); itens[(i + 1) % itens.length].focus(); }
    if (e.key === "ArrowUp") { e.preventDefault(); itens[(i - 1 + itens.length) % itens.length].focus(); }
    if (e.key === "Escape") { fechar(); botao.focus(); }
  };
  document.addEventListener("click", (e) => { if (!e.target.closest(".novo-global")) fechar(); });
  document.getElementById("botao-prazo").onclick = () => calcularPrazo();
  document.getElementById("botao-ajuda").onclick = mostrarAtalhos;
  // Atalhos de uma tecla: só fora dos campos e sem diálogo aberto.
  document.addEventListener("keydown", (e) => {
    if (!sessao || document.body.classList.contains("sem-sessao") || e.ctrlKey || e.altKey || e.metaKey || document.querySelector("dialog[open]")) return;
    if (document.activeElement.matches("input, textarea, select, [contenteditable]")) return;
    if (e.key.toLowerCase() === "n") { e.preventDefault(); abrir(); }
    if (e.key === "?") { e.preventDefault(); mostrarAtalhos(); }
  });
}

function mostrarAtalhos() {
  const linhas = [["Ctrl K", "Pesquisar ou abrir qualquer coisa"], ["N", "Criar algo novo"], ["Enter", "Salvar o formulário aberto"],
    ["Esc", "Fechar a janela (avisa se você tinha digitado algo)"], ["Alt ←", "Voltar uma tela"], ["?", "Ver esta lista"]];
  abrirDialogo(`<h2>Atalhos do teclado</h2><div class="atalhos">${linhas.map(([t, d]) => `<kbd>${t}</kbd><span>${d}</span>`).join("")}</div>
    <h2>Dicas</h2><ul class="dicas"><li>Arraste fichas em Atendimentos e Tarefas, e compromissos na Agenda.</li>
      <li>Clique num horário vazio da linha do dia, no Início, para marcar ali.</li>
      <li>Ao abrir um processo, solte os PDFs em cima da área de documentos.</li></ul>
    <div class="barra" style="margin:14px 0 0"><span class="espaco"></span><button data-fechar>Entendi</button></div>`);
}

// ---------- cálculo de prazo ----------

/** Páscoa (algoritmo de Meeus), base dos feriados móveis. */
function pascoa(ano) {
  const a = ano % 19, b = Math.floor(ano / 100), c = ano % 100, d = b >> 2, e = b % 4, g = Math.floor((8 * b + 13) / 25);
  const h = (19 * a + b - d - g + 15) % 30, i = c >> 2, k = c % 4, l = (32 + 2 * e + 2 * i - h - k) % 7, m = Math.floor((a + 11 * h + 22 * l) / 451);
  const n = h + l - 7 * m + 114;
  return new Date(ano, Math.floor(n / 31) - 1, (n % 31) + 1);
}
const maisDias = (d, n) => { const r = new Date(d); r.setDate(r.getDate() + n); return r; };
/**
 * Só feriados nacionais por lei. Carnaval, Corpus Christi, feriados locais e suspensões do tribunal ficam de fora de propósito:
 * assim a data calculada nunca fica DEPOIS da real por causa deles.
 */
function feriadoNacional(d) {
  const fixos = { "1-1": "Confraternização", "4-21": "Tiradentes", "5-1": "Dia do Trabalho", "9-7": "Independência", "10-12": "N. Sra. Aparecida",
    "11-2": "Finados", "11-15": "República", "11-20": "Consciência Negra", "12-25": "Natal" };
  return fixos[`${d.getMonth() + 1}-${d.getDate()}`] ?? (isoDia(maisDias(pascoa(d.getFullYear()), -2)) === isoDia(d) ? "Sexta-feira Santa" : null);
}
/** Suspensão dos prazos de 20/12 a 20/01, inclusive (CPC art. 220; CLT art. 775-A). */
const noRecesso = (d) => (d.getMonth() === 11 && d.getDate() >= 20) || (d.getMonth() === 0 && d.getDate() <= 20);
const diaUtil = (d) => d.getDay() !== 0 && d.getDay() !== 6 && !feriadoNacional(d);

/** Exclui o dia da intimação e inclui o do vencimento, que cai sempre em dia útil (CPC arts. 219 e 224). */
function vencimento(inicioIso, dias, { uteis = true, recesso = true } = {}) {
  let d = new Date(inicioIso + "T00:00"), contados = 0;
  const pulados = { fimDeSemana: 0, recesso: 0, feriados: new Set() };
  const parado = (x) => recesso && noRecesso(x);
  const anotar = (x) => {
    if (parado(x)) pulados.recesso++;
    else if (feriadoNacional(x)) pulados.feriados.add(`${feriadoNacional(x)} (${data(isoDia(x)).slice(0, 5)})`);
    else pulados.fimDeSemana++;
  };
  // O primeiro dia da contagem precisa ser útil, também nos dias corridos.
  do { d = maisDias(d, 1); if (!diaUtil(d) || parado(d)) anotar(d); } while (!diaUtil(d) || parado(d));
  contados = 1;
  while (contados < dias) {
    d = maisDias(d, 1);
    if (parado(d) || (uteis && !diaUtil(d))) anotar(d); else contados++;
  }
  while (!diaUtil(d) || parado(d)) { d = maisDias(d, 1); if (!diaUtil(d) || parado(d)) anotar(d); }
  return { dia: d, pulados };
}

function calcularPrazo(padrao = {}) {
  const d = abrirDialogo(`
    <h2>Calcular prazo</h2>
    <form class="form">
      <label>Data da intimação<input type="date" name="inicio" required value="${hojeIso()}"></label>
      <label class="duplo">Prazo${escolha("dias", [[5, "5"], [8, "8"], [10, "10"], [15, "15"], [30, "30"], ["outro", "Outro"]], 15)}
        <input type="number" name="outro" min="1" max="365" placeholder="Quantos dias" hidden></label>
      <label class="duplo">Contagem${escolha("tipo", [["uteis", "Dias úteis (cível, trabalhista)"], ["corridos", "Dias corridos (penal)"]], "uteis")}</label>
      <label class="marcar"><input type="checkbox" name="recesso" checked> Parar de 20/12 a 20/01</label>
      <div class="largo prazo-resultado" aria-live="polite"><span class="suave pequeno">Vence em</span><strong id="prazo-dia"></strong><span id="prazo-falta" class="etiqueta"></span>
        <p class="suave pequeno" id="prazo-conta"></p></div>
      <p class="largo suave pequeno" style="margin:0">Considera só feriados nacionais. <strong>Confira</strong> carnaval, Corpus Christi, feriados locais e suspensões do tribunal,
        e se a data é a da publicação ou a da disponibilização no diário (a publicação é no dia útil seguinte).</p>
      <div class="acoes"><button type="submit">Marcar na agenda</button><button type="button" class="sec" id="prazo-copiar">Copiar data</button>
        <span style="flex:1"></span><button type="button" class="sec" data-fechar>Fechar</button></div>
    </form>`);
  const f = d.querySelector("form");
  let resultado = null;
  const atualizar = () => {
    f.outro.hidden = f.dias.value !== "outro";
    const dias = f.dias.value === "outro" ? +f.outro.value : +f.dias.value;
    const valido = f.inicio.value && dias >= 1 && dias <= 365;
    f.querySelector(".prazo-resultado").classList.toggle("sem", !valido);
    if (!valido) { resultado = null; return; }
    resultado = vencimento(f.inicio.value, dias, { uteis: f.tipo.value === "uteis", recesso: f.recesso.checked });
    const texto = resultado.dia.toLocaleDateString("pt-BR", { weekday: "long", day: "numeric", month: "long", year: "numeric" });
    const alvo = d.querySelector("#prazo-dia");
    if (alvo.textContent !== texto) { alvo.textContent = texto; pulsar(alvo); }
    d.querySelector("#prazo-falta").textContent = distancia(isoDia(resultado.dia));
    const p = resultado.pulados;
    d.querySelector("#prazo-conta").textContent = [p.recesso && `${p.recesso} dias da suspensão de fim de ano`, p.fimDeSemana && `${p.fimDeSemana} dias de fim de semana`,
      p.feriados.size && "feriados: " + [...p.feriados].join(", ")].filter(Boolean).join(" · ").replace(/^(.)/, "Não contou: $1") || "Nenhum dia pulado.";
  };
  f.oninput = (e) => { atualizar(); if (e.target.name === "dias" && !f.outro.hidden) f.outro.focus(); };
  atualizar();
  d.querySelector("#prazo-copiar").onclick = async () => {
    if (!resultado) return aviso("Informe a data e a quantidade de dias.", true);
    await navigator.clipboard.writeText(data(isoDia(resultado.dia))); aviso("Data copiada.");
  };
  f.onsubmit = (e) => {
    e.preventDefault();
    if (!resultado) return aviso("Informe a data e a quantidade de dias.", true);
    const dias = f.dias.value === "outro" ? f.outro.value : f.dias.value;
    editarCompromisso(null, () => rotear(), { ...padrao, tipo: "Prazo", titulo: padrao.titulo ?? "Prazo: ", inicio: isoDia(resultado.dia) + "T00:00",
      observacoes: `Prazo de ${dias} dias ${f.tipo.value === "uteis" ? "úteis" : "corridos"}, intimação em ${data(f.inicio.value)}. Conferir feriados locais e suspensões.` });
  };
}
