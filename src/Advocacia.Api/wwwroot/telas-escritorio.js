// Telas do dia a dia: início, atendimentos (CRM), clientes, agenda, tarefas e equipe.
"use strict";

const COR_TIPO = { Audiencia: "#b42318", Pericia: "#e8a317", Reuniao: "#1c7ed6", Retorno: "#2f9e44", Prazo: "#7b4fd1", Outro: "#55607a" };
const tiposEscolha = (atual) => escolha("tipo", Object.entries(TIPOS_COMPROMISSO).map(([v, t]) => [v, t, COR_TIPO[v]]), atual);
const falhaGoogle = (c) => (c.googleErro ? ` <span title="Não foi para o Google Agenda: ${esc(c.googleErro)}">⚠️</span>` : "");
const plural = (n, um, varios) => `${n} ${n === 1 ? um : varios}`;

/** Botões "hoje / amanhã / +7 dias" que preenchem o campo de data ao lado. */
const datasRapidas = (campo, dias = [[0, "Hoje"], [1, "Amanhã"], [7, "+7 dias"], [15, "+15"]]) =>
  `<span class="rapidas">${dias.map(([n, t]) => `<button type="button" data-rapida="${n}" data-campo="${campo}">${t}</button>`).join("")}</span>`;
document.addEventListener("click", (e) => {
  const b = e.target.closest("[data-rapida]");
  if (!b) return;
  e.preventDefault();
  const campo = b.closest("form").elements[b.dataset.campo];
  campo.value = isoDia(maisDias(new Date(), +b.dataset.rapida));
  campo.dispatchEvent(new Event("input", { bubbles: true }));
  pulsar(campo);
});

/** Conclui uma tarefa, com "Desfazer" no aviso. */
async function concluirTarefa(id, colunaAntes, depois) {
  await api(`/api/tarefas/${id}/mover`, { method: "PUT", body: { coluna: "Feito", posicao: 0 } });
  aviso("Tarefa concluída.", false, async () => {
    await api(`/api/tarefas/${id}/mover`, { method: "PUT", body: { coluna: colunaAntes, posicao: 0 } });
    depois?.();
  });
}

// =====================================================================
// Início
// =====================================================================

rota(/^#\/inicio$/, async () => {
  const [p, andamentos, tarefas, clientes] = await Promise.all([
    api("/api/inicio"), api("/api/andamentos/novos").catch(() => []), api("/api/tarefas"), api("/api/clientes?tamanho=1"),
  ]);
  const agora = new Date();
  const nomeDia = agora.toLocaleDateString("pt-BR", { weekday: "long", day: "numeric", month: "long" });
  const saudacao = agora.getHours() < 12 ? "Bom dia" : agora.getHours() < 18 ? "Boa tarde" : "Boa noite";
  const feitasHoje = tarefas.filter((t) => t.coluna === "Feito" && t.concluidaEm && isoDia(new Date(t.concluidaEm)) === hojeIso()).length;

  // Próximos dias agrupados por data.
  const porDia = {};
  for (const c of p.proximosCompromissos) (porDia[c.inicio.slice(0, 10)] ??= []).push(c);
  const nomeData = (iso) => `${new Date(iso + "T12:00").toLocaleDateString("pt-BR", { weekday: "long", day: "2-digit", month: "2-digit" })}<em>${distancia(iso)}</em>`;
  const evento = (c) => `
    <button type="button" class="evento ${c.tipo} item-inicio" data-compromisso="${c.id}">
      <span class="hora">${hora(c.inicio)}</span>
      <span style="flex:1"><span class="bloco">${esc(c.titulo)} <span class="suave pequeno">· ${TIPOS_COMPROMISSO[c.tipo]}</span>${falhaGoogle(c)}</span>
        ${[c.clienteNome, c.local].some(Boolean) ? `<span class="suave pequeno bloco">${[c.clienteNome, c.local].filter(Boolean).map(esc).join(" · ")}</span>` : ""}</span>
      ${pessoa(c.responsavelNome)}</button>`;

  const contagem = (s) => p.atendimentosPorStatus[s] ?? 0;
  const pendencias = [
    ["Aguardando documentos", contagem("AguardandoDocumentos"), "#/atendimentos", "AguardandoDocumentos"],
    ["Propostas enviadas", contagem("PropostaEnviada"), "#/atendimentos", "PropostaEnviada"],
    ["Clientes com documentos pendentes", p.clientesComDocumentosPendentes, "#/clientes?pendentes=1", null],
  ];

  // Só contagens: valores em dinheiro ficam na Cobrança, que tem acesso restrito.
  const novosAndamentos = andamentos.reduce((t, n) => t + n.novas, 0);
  const serio = (c) => c.tipo === "Audiencia" || c.tipo === "Prazo";
  const audiencias = [...p.compromissosHoje, ...p.proximosCompromissos].filter(serio);
  const indicadores = [
    ["agenda", "Compromissos hoje", p.compromissosHoje.length, "#/agenda", false],
    ["prazo", "Audiências e prazos em 7 dias", audiencias.length, "#/agenda", p.compromissosHoje.some(serio)],
    ["atendimento", "Atendimentos novos", contagem("Novo"), "#/atendimentos", false],
    ["processo", "Andamentos novos", novosAndamentos, "#/processos", false],
  ];

  const proximo = p.compromissosHoje.find((c) => hora(c.inicio) !== "dia todo" && new Date(c.inicio) > agora);
  const faltam = proximo && Math.round((new Date(proximo.inicio) - agora) / 6e4);
  const resumo = proximo
    ? `Próximo: <strong>${hora(proximo.inicio)}</strong>, ${esc(proximo.titulo)} <span class="falta">em ${faltam >= 60 ? `${Math.floor(faltam / 60)}h${String(faltam % 60).padStart(2, "0")}` : faltam + " min"}</span>`
    : p.compromissosHoje.length ? "Sem mais compromissos com hora marcada hoje." : "Nenhum compromisso hoje.";

  const primeiroNome = (sessao?.nome ?? "").split(" ")[0];
  app.innerHTML = `
    <div class="faixa-viva">
      <canvas aria-hidden="true"></canvas>
      <div class="cabecalho-inicio">
        <div class="ola"><div class="suave">${esc(nomeDia.charAt(0).toUpperCase() + nomeDia.slice(1))}</div>
          <h1>${saudacao}${primeiroNome ? `, <span class="destaque-ouro">${esc(primeiroNome)}</span>` : ""}</h1><div class="resumo-dia">${resumo}</div></div>
        <a class="balanca" href="#/tarefas" id="balanca"></a>
        <div class="acoes-inicio">
          <button id="novo-compromisso">${icone("agenda")}Compromisso</button>
          <button class="sec" id="nova-tarefa">${icone("tarefa")}Tarefa</button>
          <button class="sec" id="novo-atendimento">${icone("atendimento")}Atendimento</button>
        </div>
      </div>
    </div>

    ${clientes.total === 0 ? `<div class="cartao passos-iniciais"><h2>Primeiros passos</h2><div class="barra" style="margin:0">
      <a class="botao" href="#/clientes/novo">1. Cadastre o primeiro cliente</a>${document.querySelector('.menu [data-secao="equipe"]').hidden ? "" : `<a class="botao sec" href="#/equipe">2. Confira a equipe e as mensagens</a>`}
      <span class="suave pequeno">Processos, agenda, tarefas e cobranças se ligam ao cliente.</span></div></div>` : ""}

    <div class="indicadores">${indicadores.map(([ico, rotulo, n, link, alerta]) => `
      <a class="indicador${alerta ? " urgente" : ""}${n ? "" : " zerado"}" href="${link}">${icone(ico)}<div><div class="numero" data-contar="${n}">${n}</div><div class="rotulo">${rotulo}</div></div></a>`).join("")}</div>

    <div class="cartao dia-de-hoje">
      <div class="barra" style="margin-bottom:10px"><h2 style="margin:0">Seu dia</h2>
        <span class="suave pequeno so-mouse">Clique num horário livre para marcar.</span><span class="espaco"></span><a href="#/agenda" class="pequeno">Abrir a agenda</a></div>
      <div id="linha-dia"></div>
      <div class="so-toque">${p.compromissosHoje.length ? p.compromissosHoje.map(evento).join("") : `<div class="vazio">Nenhum compromisso hoje.</div>`}</div>
    </div>

    <div class="duas">
      <div class="cartao">
        <h2>Próximos 7 dias</h2>
        ${Object.keys(porDia).length
          ? Object.entries(porDia).map(([dia, itens]) => `<div class="dia-inicio">${nomeData(dia)}</div>${itens.map(evento).join("")}`).join("")
          : `<div class="vazio">Nada marcado.</div>`}
      </div>

      <div>
        <div class="cartao">
          <div class="barra" style="margin-bottom:8px"><h2 style="margin:0">Tarefas de hoje</h2><span class="espaco"></span>
            <a class="pequeno" href="#/tarefas">Ver todas</a></div>
          <ul class="lista-simples" id="tarefas-hoje">${p.tarefasHoje.map((t) => `
            <li><input type="checkbox" data-concluir="${t.id}" data-coluna="${t.coluna}" aria-label="Concluir: ${esc(t.titulo)}">
              <button type="button" class="texto-tarefa" data-tarefa="${t.id}">${esc(t.titulo)}${[t.responsavelNome, t.clienteNome].some(Boolean) || t.prazo ? `<span class="suave pequeno bloco">${t.prazo ? `<span class="${t.prazo < hojeIso() ? "atrasada" : ""}">prazo ${distancia(t.prazo)}</span>` : ""}${[t.responsavelNome, t.clienteNome].filter(Boolean).map((x) => (" · " + esc(x))).join("")}</span>`.replace('bloco"> · ', 'bloco">') : ""}</button></li>`).join("")}</ul>
          ${p.tarefasHoje.length ? "" : `<div class="vazio">Nenhuma tarefa para hoje.</div>`}
          <form id="tarefa-rapida"><input class="nova-ficha" name="titulo" placeholder="+ Anotar uma tarefa para hoje (Enter)" autocomplete="off"></form>
        </div>

        ${andamentos.length ? `
        <div class="cartao">
          <h2>Andamentos novos</h2>
          <ul class="lista-simples">${andamentos.map((n) => `
            <li><a href="#/processos/${n.processoId}" style="flex:1;text-decoration:none"><div>${esc(n.titulo)} <span class="etiqueta nova">${plural(n.novas, "novo", "novos")}</span></div>
              <div class="suave pequeno">${esc(n.clienteNome)} · ${new Date(n.ultimaData).toLocaleDateString("pt-BR")}: ${esc(n.ultimaNome)}</div></a></li>`).join("")}</ul>
        </div>` : ""}

        <div class="cartao">
          <h2>Esperando resposta</h2>
          <ul class="lista-simples pendencias">${pendencias.map(([rotulo, n, link, status]) => `
            <li><a href="${link}" class="${n ? "" : "zerado"}">
              <span style="flex:1">${status ? pontoStatus(status) : ""}${rotulo}</span><strong>${n}</strong></a></li>`).join("")}</ul>
        </div>
      </div>
    </div>`;
  redeViva(app.querySelector(".faixa-viva canvas"));
  linhaDoDia(document.getElementById("linha-dia"), p.compromissosHoje);
  const pesar = balanca(document.getElementById("balanca"), p.tarefasHoje.length, feitasHoje);

  document.getElementById("novo-compromisso").onclick = () => editarCompromisso(null, () => rotear());
  document.getElementById("nova-tarefa").onclick = () => editarTarefa(null, () => rotear(), { coluna: "Hoje" });
  document.getElementById("novo-atendimento").onclick = () => editarAtendimento(null);
  app.querySelectorAll("[data-compromisso]").forEach((el) => (el.onclick = () => editarCompromisso(+el.dataset.compromisso, () => rotear())));
  app.querySelectorAll("[data-tarefa]").forEach((el) => (el.onclick = () => editarTarefa(+el.dataset.tarefa, () => rotear())));
  let restam = p.tarefasHoje.length, feitas = feitasHoje;
  app.querySelectorAll("[data-concluir]").forEach((el) => (el.onchange = async () => {
    el.disabled = true;
    try { await concluirTarefa(+el.dataset.concluir, el.dataset.coluna, () => rotear()); }
    catch (err) { el.disabled = false; el.checked = false; return aviso(err.message, true); }
    el.closest("li").classList.add("feita");
    pesar(--restam, ++feitas);
  }));
  aoEnviar(document.getElementById("tarefa-rapida"), async (corpo) => {
    if (!corpo.titulo?.trim()) return;
    await api("/api/tarefas", { method: "POST", body: { titulo: corpo.titulo.trim(), coluna: "Hoje", responsavelId: sessao.membroId ?? null } });
    await rotear();
    document.querySelector("#tarefa-rapida input")?.focus();
  });
  contarAte(app);
  trazerDoGoogle();
});

/** Números dos indicadores sobem de 0 até o valor (só enfeite; respeita quem pediu menos movimento). */
function contarAte(raiz) {
  // Aba em segundo plano não anima (o navegador pausa): deixa o número certo que já está escrito.
  if (poucoMovimento() || document.hidden) return;
  raiz.querySelectorAll("[data-contar]").forEach((el) => {
    const alvo = +el.dataset.contar;
    if (!alvo) return;
    const inicio = performance.now();
    const passo = (t) => {
      const f = Math.max(0, Math.min(1, (t - inicio) / 500));
      el.textContent = Math.round(alvo * (1 - Math.pow(1 - f, 3)));
      if (f < 1) requestAnimationFrame(passo);
    };
    requestAnimationFrame(passo);
  });
}

/**
 * Balança do dia: tarefas a fazer de um lado, feitas do outro. Pende para onde pesa mais, balança com o mouse
 * e tomba quando uma tarefa é concluída. Devolve a função que troca os pesos.
 */
function balanca(el, aFazer, feitas) {
  const L = 66, CX = 110, CY = 20;
  const prato = (lado) => `<g data-prato="${lado}"><path class="fio" d="M0 0L-20 34M0 0L20 34"/><path class="prato" d="M-24 34h48a24 13 0 0 1-48 0z"/><g class="pesos"></g></g>`;
  el.innerHTML = `<svg viewBox="0 0 220 104" aria-hidden="true"><path class="coluna-b" d="M110 20v74M88 97h44M96 94h28"/><g class="travessao"><path d="M44 20h132"/></g>
      <circle class="pino" cx="110" cy="20" r="5"/>${prato("e")}${prato("d")}</svg><span class="legenda-b"><span></span><span></span></span>`;
  const viga = el.querySelector(".travessao"), [pe, pd] = el.querySelectorAll("[data-prato]"), [te, td] = el.querySelectorAll(".legenda-b span");
  let ang = 0, vel = 0, alvo = 0, rodando = false;
  const desenhar = () => {
    const r = (ang * Math.PI) / 180, dx = Math.cos(r) * L, dy = Math.sin(r) * L;
    viga.setAttribute("transform", `rotate(${ang} ${CX} ${CY})`);
    // Os pratos ficam na vertical e atrasam um pouco em relação à viga, como numa balança de verdade.
    pe.setAttribute("transform", `translate(${CX - dx} ${CY - dy}) rotate(${-vel * 3})`);
    pd.setAttribute("transform", `translate(${CX + dx} ${CY + dy}) rotate(${-vel * 3})`);
  };
  const passo = () => {
    if (!el.isConnected) return;
    vel += (alvo - ang) * 0.018; vel *= 0.955; ang += vel;
    ang = Math.max(-19, Math.min(19, ang));
    desenhar();
    if (Math.abs(vel) < 0.004 && Math.abs(alvo - ang) < 0.02) { ang = alvo; vel = 0; desenhar(); rodando = false; return; }
    requestAnimationFrame(passo);
  };
  const acordar = () => { if (!rodando && !poucoMovimento()) { rodando = true; requestAnimationFrame(passo); } };
  const pesos = (g, n) => (g.querySelector(".pesos").innerHTML = Array.from({ length: Math.min(n, 9) }, (_, i) => {
    const linha = i < 4 ? 0 : i < 7 ? 1 : 2, naLinha = [4, 3, 2][linha], pos = i - [0, 4, 7][linha], total = Math.min(naLinha, Math.min(n, 9) - [0, 4, 7][linha]);
    return `<circle cx="${(pos - (total - 1) / 2) * 9.4}" cy="${29.5 - linha * 8.2}" r="4.4"/>`;
  }).join(""));
  const pesar = (a, f) => {
    pesos(pe, a); pesos(pd, f);
    te.textContent = `${a} a fazer`; td.textContent = plural(f, "feita hoje", "feitas hoje");
    el.setAttribute("aria-label", `Tarefas de hoje: ${a} a fazer, ${f} feitas. Abrir tarefas.`);
    alvo = Math.max(-13, Math.min(13, (f - a) * 4.5));
    if (poucoMovimento()) { ang = alvo; desenhar(); } else { vel += f ? 0.9 : 0; acordar(); }
  };
  desenhar(); pesar(aFazer, feitas);
  el.onpointermove = (e) => { vel += Math.max(-0.5, Math.min(0.5, e.movementX * 0.02)); acordar(); };
  return pesar;
}

/** O dia em uma linha: compromissos no horário, a hora de agora andando e clique no vago para marcar. */
function linhaDoDia(el, compromissos) {
  const comHora = compromissos.filter((c) => hora(c.inicio) !== "dia todo"), diaTodo = compromissos.filter((c) => hora(c.inicio) === "dia todo");
  const min = (c) => +c.inicio.slice(11, 13) * 60 + +c.inicio.slice(14, 16);
  const ini = Math.min(8, ...comHora.map((c) => Math.floor(min(c) / 60))), fim = Math.max(19, ...comHora.map((c) => Math.ceil(min(c) / 60) + 1));
  const total = (fim - ini) * 60, pct = (m) => ((m - ini * 60) / total) * 100, largura = 88;
  // Quem ficaria em cima do outro desce uma linha.
  const linhas = [];
  const posicoes = [...comHora].sort((a, b) => min(a) - min(b)).map((c) => {
    let l = linhas.findIndex((f) => f <= min(c)); if (l < 0) l = linhas.length;
    linhas[l] = min(c) + largura; return [c, l];
  });
  el.innerHTML = `
    ${diaTodo.length ? `<div class="dia-todo">${diaTodo.map((c) => `<button type="button" class="evento ${c.tipo}" data-compromisso="${c.id}"><span class="hora">dia todo</span> ${esc(c.titulo)}</button>`).join("")}</div>` : ""}
    <div class="trilha" style="height:${26 + Math.max(1, linhas.length) * 60}px">
      ${Array.from({ length: fim - ini }, (_, i) => `<span class="marca-hora" style="left:${(i / (fim - ini)) * 100}%">${ini + i}h</span>`).join("")}
      <span class="fantasma" hidden></span>
      ${posicoes.map(([c, l]) => `<button type="button" class="evento ${c.tipo}" data-compromisso="${c.id}" data-min="${min(c)}" style="left:${Math.min(pct(min(c)), 100 - (largura / total) * 100)}%;width:calc(${(largura / total) * 100}% - 4px);top:${26 + l * 60}px" title="${esc(c.titulo)}${c.clienteNome ? " · " + esc(c.clienteNome) : ""}">
        <span class="corta"><span class="hora">${hora(c.inicio)}</span> ${esc(c.titulo)}</span><span class="corta suave">${esc(c.clienteNome ?? TIPOS_COMPROMISSO[c.tipo])}</span></button>`).join("")}
      <span class="agora" hidden><b></b></span>
    </div>`;
  const trilha = el.querySelector(".trilha"), fantasma = el.querySelector(".fantasma"), agora = el.querySelector(".agora");
  const andar = () => {
    if (!el.isConnected) return clearInterval(relogio);
    const n = new Date(), m = n.getHours() * 60 + n.getMinutes(), p = pct(m);
    agora.hidden = p < 0 || p > 100;
    agora.style.left = p + "%";
    agora.querySelector("b").textContent = n.toTimeString().slice(0, 5);
    el.querySelectorAll("[data-min]").forEach((b) => b.classList.toggle("passou", +b.dataset.min + 60 < m));
  };
  const relogio = setInterval(andar, 30000);
  andar();
  const horario = (e) => {
    const r = trilha.getBoundingClientRect(), m = ini * 60 + Math.floor(((e.clientX - r.left) / r.width) * total / 30) * 30;
    return Math.max(ini * 60, Math.min(fim * 60 - 30, m));
  };
  const texto = (m) => `${String(Math.floor(m / 60)).padStart(2, "0")}:${String(m % 60).padStart(2, "0")}`;
  trilha.onpointermove = (e) => {
    fantasma.hidden = !!e.target.closest(".evento");
    const m = horario(e);
    fantasma.style.left = pct(m) + "%"; fantasma.textContent = "+ " + texto(m);
  };
  trilha.onpointerleave = () => (fantasma.hidden = true);
  trilha.onclick = (e) => { if (!e.target.closest(".evento")) editarCompromisso(null, () => rotear(), { inicio: `${hojeIso()}T${texto(horario(e))}` }); };
}

function itemAgenda(c) {
  return `<button type="button" class="evento ${c.tipo} item-inicio" data-compromisso="${c.id}">
    <span class="hora">${new Date(c.inicio).toLocaleDateString("pt-BR", { day: "2-digit", month: "2-digit" })} ${hora(c.inicio)}</span>
    <span style="flex:1">${esc(c.titulo)}${falhaGoogle(c)}<span class="suave pequeno bloco">${[TIPOS_COMPROMISSO[c.tipo], c.local].filter(Boolean).map(esc).join(" · ")}</span></span>
    <span class="etiqueta">${distancia(c.inicio)}</span></button>`;
}

// =====================================================================
// Atendimentos (CRM)
// =====================================================================

rota(/^#\/atendimentos$/, async () => {
  const [lista, membros] = await Promise.all([api("/api/atendimentos"), equipe()]);
  const filtroResp = parametro("responsavel") ?? "";
  const visiveis = filtroResp ? lista.filter((a) => String(a.responsavelId) === filtroResp) : lista;
  const ordem = Object.keys(STATUS_ATENDIMENTO);
  const parado = (a) => Math.floor((Date.now() - new Date(a.atualizadoEm)) / 864e5);
  const aberto = (s) => s !== "ClienteFechado" && s !== "NaoFechou";

  app.innerHTML = `
    <div class="titulo-tela"><div><h1>Atendimentos</h1><p>Quem procurou o escritório, do primeiro contato até fechar. Arraste a ficha para mudar de etapa.</p></div>
      <button id="novo-atend">+ Novo atendimento</button></div>
    <div class="barra">
      <input id="busca-ficha" type="search" placeholder="Filtrar por nome, telefone ou área" size="32">
      <select id="filtro-resp" aria-label="Responsável">${opcoes(membros.map((m) => [m.id, m.nome]), filtroResp, "Todos os responsáveis")}</select>
    </div>
    <div class="quadro">
      ${Object.entries(STATUS_ATENDIMENTO).map(([s, info], i) => {
        const itens = visiveis.filter((a) => a.status === s), proximo = aberto(s) ? ordem[i + 1] : null;
        return `<div class="coluna" data-coluna="${s}" style="--cor:${info.cor}">
          <h3>${info.rotulo}<span class="contagem">${itens.length}</span></h3>
          <div class="fichas" data-vazio="Solte uma ficha aqui">${itens.map((a) => `
            <div class="ficha" draggable="true" data-id="${a.id}" tabindex="0" role="button" data-texto="${esc([a.nome, a.telefone, foneFmt(a.telefone), a.area].join(" ").toLowerCase())}">
              <div class="titulo">${esc(a.nome)}</div>
              <div class="linha">${[a.area, a.origem && "via " + a.origem].filter(Boolean).map(esc).join(" · ")}</div>
              ${aberto(s) && parado(a) >= 3 ? `<div class="linha ${parado(a) >= 7 ? "atrasada" : ""}">Sem novidade há ${parado(a)} dias</div>` : ""}
              <div class="rodape-ficha">${pessoa(a.responsavelNome)}<span class="espaco"></span>
                ${a.telefone ? `<a class="icone-botao whats-leve" target="_blank" href="https://wa.me/${waNum(a.telefone)}" title="WhatsApp: ${foneFmt(a.telefone)}" aria-label="WhatsApp">${icone("fone")}</a>` : ""}
                ${a.clienteId ? `<a class="icone-botao" href="#/clientes/${a.clienteId}" title="Abrir a ficha do cliente" aria-label="Abrir a ficha do cliente">${icone("cliente")}</a>` : ""}
                ${proximo ? `<button type="button" class="icone-botao" data-avancar="${proximo}" title="Passar para ${STATUS_ATENDIMENTO[proximo].rotulo}" aria-label="Passar para ${STATUS_ATENDIMENTO[proximo].rotulo}">›</button>` : ""}</div>
            </div>`).join("")}</div>
        </div>`;
      }).join("")}
    </div>`;

  const mudar = async (id, status) => {
    const a = lista.find((x) => x.id === id), antes = a.status;
    if (antes === status) return;
    await api(`/api/atendimentos/${id}/status`, { method: "PUT", body: { status } });
    if (status === "ClienteFechado" && !a.clienteId) {
      festejar(document.querySelector(`.ficha[data-id="${id}"]`));
      if (await confirmar(`${a.nome} fechou com o escritório!`, "Criar agora a ficha de cliente, com a lista de documentos?", { botao: "Criar ficha", cancelar: "Depois" })) return converterAtendimento(id);
    } else {
      aviso(`${a.nome}: ${STATUS_ATENDIMENTO[status].rotulo.toLowerCase()}.`, false, async () => {
        await api(`/api/atendimentos/${id}/status`, { method: "PUT", body: { status: antes } }); rotear();
      });
    }
    rotear();
  };

  document.getElementById("novo-atend").onclick = () => editarAtendimento(null);
  document.getElementById("filtro-resp").onchange = (e) =>
    (location.hash = "#/atendimentos" + (e.target.value ? `?responsavel=${e.target.value}` : ""));
  filtrarFichas(document.getElementById("busca-ficha"));
  ligarFichas((id) => editarAtendimento(id));
  app.querySelectorAll("[data-avancar]").forEach((b) => (b.onclick = async () => {
    b.disabled = true;
    try { await mudar(+b.closest(".ficha").dataset.id, b.dataset.avancar); } catch (err) { b.disabled = false; aviso(err.message, true); }
  }));
  ligarQuadro(app, mudar);

  const abrir = parametro("abrir");
  if (abrir) editarAtendimento(+abrir || null);
});

/** Clique ou Enter na ficha abre; botões e links dentro dela fazem só o que dizem. */
function ligarFichas(abrir) {
  app.querySelectorAll(".ficha").forEach((f) => {
    f.onclick = (e) => { if (!e.target.closest("a, button, input")) abrir(+f.dataset.id); };
    f.onkeydown = (e) => { if (e.key === "Enter" && e.target === f) abrir(+f.dataset.id); };
  });
}
function filtrarFichas(campo) {
  campo.oninput = () => {
    const t = campo.value.trim().toLowerCase();
    app.querySelectorAll(".ficha").forEach((f) => (f.hidden = !!t && !f.dataset.texto.includes(t)));
    app.querySelectorAll(".coluna").forEach((c) => (c.querySelector(".contagem").textContent = c.querySelectorAll(".ficha:not([hidden])").length));
  };
}

async function editarAtendimento(id) {
  const [a, membros] = await Promise.all([id ? api(`/api/atendimentos/${id}`) : Promise.resolve({ status: "Novo", responsavelId: sessao.membroId }), equipe()]);
  const d = abrirDialogo(`
    <h2>${id ? esc(a.nome) : "Novo atendimento"}</h2>
    <form class="form" id="f-atend">
      <label class="duplo">Nome<input name="nome" required value="${esc(a.nome)}" autofocus autocomplete="off"></label>
      <label>Telefone / WhatsApp<input name="telefone" value="${esc(foneFmt(a.telefone))}" placeholder="(51) 99999-0000" data-mascara="fone" inputmode="tel"></label>
      ${id ? `<label class="largo">Etapa${escolha("status", Object.entries(STATUS_ATENDIMENTO).map(([k, v]) => [k, v.rotulo, v.cor]), a.status)}</label>` : `<input type="hidden" name="status" value="Novo">`}
      <label>Área<select name="area">${opcoesLista(AREAS, a.area)}</select></label>
      <label>Como chegou<select name="origem">${opcoesLista(ORIGENS, a.origem)}</select></label>
      <label>Responsável<select name="responsavelId" data-num>${opcoesEquipe(membros, a.responsavelId)}</select></label>
      <label class="largo">Observações<textarea name="observacoes" rows="4" placeholder="O que a pessoa contou, o que falta…">${esc(a.observacoes)}</textarea></label>
      <div class="acoes">
        <button>Salvar</button>
        <button type="button" class="sec" data-fechar>Cancelar</button>
        <span style="flex:1"></span>
        ${id && a.telefone ? `<a class="botao whats" target="_blank" href="https://wa.me/${waNum(a.telefone)}">WhatsApp</a>` : ""}
        ${id && !a.clienteId ? `<button type="button" class="sec" id="converter">Virar cliente</button>` : ""}
        ${id && a.clienteId ? `<a class="botao sec" href="#/clientes/${a.clienteId}" data-fechar>Ver cliente</a>` : ""}
        ${id ? `<button type="button" class="perigo" id="excluir">Excluir</button>` : ""}
      </div>
    </form>
    ${id ? `<p class="suave pequeno">Criado em ${dataHora(a.criadoEm)} · atualizado em ${dataHora(a.atualizadoEm)}</p>` : ""}`);

  aoEnviar(d.querySelector("form"), async (corpo) => {
    await api(id ? `/api/atendimentos/${id}` : "/api/atendimentos", { method: id ? "PUT" : "POST", body: corpo });
    d.close(); aviso("Atendimento salvo.");
    if (location.hash.startsWith("#/atendimentos?abrir")) history.replaceState(history.state, "", "#/atendimentos");
    if (/^#\/(atendimentos|inicio)/.test(location.hash || "#/inicio")) rotear();
  });
  d.querySelector("#converter")?.addEventListener("click", () => { d.close(); converterAtendimento(id); });
  d.querySelector("#excluir")?.addEventListener("click", async () => {
    if (!(await confirmarExclusao(`o atendimento de ${a.nome}`))) return;
    try { await api(`/api/atendimentos/${id}`, { method: "DELETE" }); d.close(); aviso("Atendimento excluído."); rotear(); }
    catch (err) { aviso(err.message, true); }
  });
}

async function converterAtendimento(id) {
  try {
    const c = await api(`/api/atendimentos/${id}/converter`, { method: "POST" });
    aviso("Cliente criado com a lista de documentos.");
    location.hash = `#/clientes/${c.id}`;
  } catch (err) { aviso(err.message, true); rotear(); }
}

// =====================================================================
// Clientes
// =====================================================================

rota(/^#\/clientes$/, async () => {
  const soPendentes = parametro("pendentes") === "1";
  app.innerHTML = `
    <div class="titulo-tela"><div><h1>Clientes</h1><p id="total-clientes">&nbsp;</p></div>
      <a class="botao" href="#/clientes/novo">+ Novo cliente</a></div>
    <div class="barra">
      <input id="busca" type="search" placeholder="Filtrar por nome, CPF ou telefone" size="36">
      <div class="chips" id="pendentes">${[["", "Todos"], ["1", "Faltando documentos"]].map(([v, t]) => `<button type="button" class="chip${(v === "1") === soPendentes ? " ativo" : ""}" data-v="${v}">${t}</button>`).join("")}</div>
    </div>
    <div id="lista"></div>`;
  pilulaDeslizante(document.getElementById("pendentes"));
  const carregar = async () => {
    const termo = document.getElementById("busca").value.trim();
    const pend = document.querySelector("#pendentes .ativo").dataset.v === "1";
    const p = await api(`/api/clientes?tamanho=200&busca=${encodeURIComponent(termo)}${pend ? "&pendentes=true" : ""}`);
    const lista = document.getElementById("lista");
    if (!lista) return;
    document.getElementById("total-clientes").textContent = plural(p.total, "cliente", "clientes") + (termo || pend ? ` no filtro` : "");
    lista.innerHTML = p.itens.length === 0
      ? (termo || pend ? telaVazia("cliente", "Ninguém encontrado", pend ? "Nenhum cliente com documento faltando neste filtro." : "Confira o nome ou tente só um pedaço dele.")
        : telaVazia("cliente", "Nenhum cliente ainda", "Cadastre o primeiro: a lista de documentos já nasce pronta.", `<a class="botao" href="#/clientes/novo">+ Novo cliente</a>`))
      : `<table class="tabela-clientes"><tr><th>Nome</th><th>Contato</th><th>CPF/CNPJ</th><th>Processos</th><th>Documentos</th></tr>
        ${p.itens.map((c) => { const f = c.whatsApp || c.telefone; return `<tr class="link" data-ir="#/clientes/${c.id}">
          <td><a class="com-bola" href="#/clientes/${c.id}">${avatar(c.nome)}${esc(c.nome)}</a></td>
          <td>${f ? `<span class="com-bola">${foneFmt(f)}<a class="icone-botao whats-leve" target="_blank" href="https://wa.me/${waNum(f)}" title="Abrir no WhatsApp" aria-label="WhatsApp de ${esc(c.nome)}">${icone("fone")}</a></span>` : `<span class="suave">sem telefone</span>`}</td>
          <td>${docFmt(c.cpfCnpj)}</td><td>${c.processos || ""}</td>
          <td>${c.documentosPendentes ? `<span class="etiqueta falta">${c.documentosPendentes === 1 ? "falta 1" : `faltam ${c.documentosPendentes}`}</span>` : `<span class="etiqueta ligada">completo</span>`}</td></tr>`; }).join("")}</table>
        ${p.total > p.itens.length ? `<p class="suave">Mostrando ${p.itens.length} de ${p.total}. Use o filtro para achar os outros.</p>` : ""}`;
  };
  ligarLinhas(document.getElementById("lista"));
  let t;
  document.getElementById("busca").oninput = () => { clearTimeout(t); t = setTimeout(carregar, 200); };
  document.getElementById("pendentes").onclick = (e) => {
    const chip = e.target.closest(".chip"); if (!chip) return;
    document.querySelectorAll("#pendentes .chip").forEach((b) => b.classList.toggle("ativo", b === chip)); carregar();
  };
  await carregar();
});

/** Clicar em qualquer ponto da linha abre o registro; links e botões da linha seguem funcionando. */
function ligarLinhas(caixa) {
  caixa.addEventListener("click", (e) => {
    if (e.target.closest("a, button, input") || String(getSelection())) return;
    const tr = e.target.closest("tr[data-ir]"); if (tr) location.hash = tr.dataset.ir;
  });
}

rota(/^#\/clientes\/novo$/, () => telaCliente(null));
rota(/^#\/clientes\/(\d+)$/, (id) => telaCliente(+id));

function formCliente(c) {
  return `
    <label class="duplo">Nome completo<input name="nome" required value="${esc(c.nome)}" autofocus autocomplete="off"></label>
    <label>WhatsApp<input name="whatsApp" value="${esc(foneFmt(c.whatsApp))}" placeholder="(51) 99999-0000" data-mascara="fone" inputmode="tel"></label>
    <label>CPF ou CNPJ<input name="cpfCnpj" value="${esc(docFmt(c.cpfCnpj))}" data-mascara="doc" inputmode="numeric"></label>
    <label>RG<input name="rg" value="${esc(c.rg)}"></label>
    <label>Data de nascimento<input name="dataNascimento" type="date" value="${esc(c.dataNascimento)}"></label>
    <label>Outro telefone<input name="telefone" value="${esc(foneFmt(c.telefone))}" data-mascara="fone" inputmode="tel"></label>
    <label class="duplo">E-mail<input name="email" type="email" value="${esc(c.email)}"></label>
    <label class="largo">Endereço<input name="endereco" value="${esc(c.endereco)}"></label>
    <label class="largo">Observações<textarea name="observacoes" rows="2">${esc(c.observacoes)}</textarea></label>`;
}

async function telaCliente(id) {
  if (!id) {
    app.innerHTML = `
      <div class="titulo-tela"><div><h1>Novo cliente</h1><p>Só o nome é obrigatório. O resto pode ser preenchido depois.</p></div></div>
      <form class="cartao form" id="form">${formCliente({})}
        <div class="largo" id="ja-existe" hidden></div>
        <div class="acoes"><button>Salvar</button><button type="button" class="sec" onclick="history.back()">Cancelar</button>
          <span class="suave pequeno">A lista de documentos (RG, CPF, comprovante, procuração, contrato, CNIS) é criada junto.</span></div>
      </form>`;
    const form = document.getElementById("form"), caixa = document.getElementById("ja-existe");
    form.nome.focus();
    // Evita cadastrar duas vezes a mesma pessoa.
    let t;
    form.addEventListener("input", (e) => {
      if (!["nome", "cpfCnpj", "whatsApp"].includes(e.target.name)) return;
      clearTimeout(t);
      const valor = e.target.name === "nome" ? e.target.value.trim() : soDigitos(e.target.value);
      if (valor.length < 5) return void (caixa.hidden = true);
      t = setTimeout(async () => {
        const p = await api(`/api/clientes?tamanho=3&busca=${encodeURIComponent(valor)}`).catch(() => null);
        if (!p || !caixa.isConnected) return;
        caixa.hidden = !p.itens.length;
        caixa.innerHTML = `<div class="dica-existe">Já existe parecido: ${p.itens.map((c) => `<a href="#/clientes/${c.id}">${esc(c.nome)}</a>`).join(", ")}</div>`;
      }, 350);
    });
    aoEnviar(form, async (corpo) => {
      const c = await api("/api/clientes", { method: "POST", body: corpo });
      aviso("Cliente cadastrado."); location.hash = `#/clientes/${c.id}`;
    });
    return;
  }

  const hoje = hojeIso();
  const [c, mensagens, agenda, tarefas] = await Promise.all([
    api(`/api/clientes/${id}`),
    api(`/api/clientes/${id}/mensagens`),
    api(`/api/agenda?clienteId=${id}&de=${hoje}&ate=${isoDia(new Date(Date.now() + 180 * 864e5))}`),
    api(`/api/tarefas?clienteId=${id}`),
  ]);
  lembrarVisto("clientes", id, c.nome);
  const whats = c.whatsApp || c.telefone;
  const contato = (ico, texto, oQue) => (texto ? `<button type="button" class="contato" data-copiar="${esc(texto)}" title="Copiar ${oQue}">${icone(ico)}${esc(texto)}</button>` : "");
  const abertas = tarefas.filter((t) => t.coluna !== "Feito");
  const dados = [["CPF/CNPJ", docFmt(c.cpfCnpj)], ["RG", c.rg], ["Nascimento", data(c.dataNascimento)], ["Outro telefone", c.whatsApp ? foneFmt(c.telefone) : ""], ["Endereço", c.endereco], ["Observações", c.observacoes]];

  app.innerHTML = `
    <div class="cartao quem">
      ${avatar(c.nome, "grande")}
      <div class="quem-texto"><h1>${esc(c.nome)}</h1>
        <div class="contatos">${contato("fone", foneFmt(whats), "o telefone")}${contato("email", c.email, "o e-mail")}${contato("documento", docFmt(c.cpfCnpj), "o CPF/CNPJ")}
          ${whats ? "" : `<button type="button" class="contato falta" data-editar-dados>${icone("fone")}Cadastrar o WhatsApp</button>`}</div></div>
      <div class="barra" style="margin:0">
        ${whats ? `<a class="botao whats" target="_blank" href="https://wa.me/${waNum(whats)}">WhatsApp</a>` : ""}
        <button class="sec" id="msg-btn">Mensagem pronta</button>
        ${temFinanceiro() ? `<a class="botao sec" href="#/cobranca?cliente=${c.id}&situacao=todas">Cobrança</a>` : ""}
      </div>
    </div>

    <div class="duas">
      <div>
        <div class="cartao">
          <h2>Anotações</h2>
          <form id="f-nota" class="anotar">
            <textarea name="texto" rows="2" placeholder="O que aconteceu? Ex.: ligou dizendo que a perícia é dia 12." required></textarea>
            <button>Anotar</button>
          </form>
          <div class="linha-tempo">${c.anotacoes.length ? c.anotacoes.map((a) => `
            <div class="anotacao">
              <div class="meta"><span>${dataHora(a.criadaEm)}</span>${a.autor ? `<span>· ${esc(a.autor)}</span>` : ""}
                <span style="flex:1"></span><button class="apagar" data-excluir-nota="${a.id}" title="Excluir esta anotação" aria-label="Excluir esta anotação">×</button></div>
              <p>${esc(a.texto)}</p>
            </div>`).join("") : `<div class="vazio">Nenhuma anotação ainda. O que for escrito aqui aparece também na pesquisa.</div>`}</div>
        </div>

        <div class="cartao">
          <div class="barra" style="margin-bottom:10px"><h2 style="margin:0">Agenda e tarefas</h2><span class="espaco"></span>
            <button class="sec mini" id="novo-comp">+ Compromisso</button>
            <button class="sec mini" id="nova-tarefa">+ Tarefa</button></div>
          ${agenda.map(itemAgenda).join("")}
          ${abertas.length ? `<ul class="lista-simples">${abertas.map((t) => `<li><input type="checkbox" data-concluir="${t.id}" data-coluna="${t.coluna}" aria-label="Concluir: ${esc(t.titulo)}">
            <button type="button" class="texto-tarefa" data-tarefa="${t.id}">${esc(t.titulo)}<span class="suave pequeno bloco">${COLUNAS_TAREFA[t.coluna].toLowerCase()}${t.responsavelNome ? " · " + esc(t.responsavelNome) : ""}</span></button></li>`).join("")}</ul>` : ""}
          ${agenda.length || abertas.length ? "" : `<div class="vazio">Nada marcado para este cliente.</div>`}
        </div>
      </div>

      <div>
        <div class="cartao">
          <div class="barra" style="margin-bottom:10px;flex-wrap:nowrap"><span class="anel" id="anel"><b></b></span>
            <div><h2 style="margin:0">Documentos</h2><span class="suave pequeno" id="docs-texto"></span></div><span class="espaco"></span>
            <button class="sec mini" id="pedir-docs">Pedir o que falta</button></div>
          <ul class="checklist">${c.checklist.map((i) => `
            <li><label><input type="checkbox" data-item="${i.id}" ${i.recebido ? "checked" : ""}><span>${esc(i.nome)}</span></label>
              <span class="suave pequeno quando">${i.recebido && i.recebidoEm ? data(i.recebidoEm) : ""}</span>
              <button class="apagar remover" data-remover-item="${i.id}" title="Tirar da lista" aria-label="Tirar ${esc(i.nome)} da lista">×</button></li>`).join("")}</ul>
          <form id="f-item" class="barra" style="margin:10px 0 0;flex-wrap:nowrap">
            <input name="nome" placeholder="Outro documento (ex.: laudo médico)" style="flex:1;min-width:0" required autocomplete="off">
            <button class="sec">Adicionar</button>
          </form>
        </div>

        <div class="cartao">
          <div class="barra" style="margin-bottom:6px"><h2 style="margin:0">Processos</h2><span class="espaco"></span>
            <a class="botao sec mini" href="#/processos/novo?cliente=${id}">+ Processo</a></div>
          ${c.processos.length ? `<ul class="lista-simples">${c.processos.map((p) => `
            <li><a href="#/processos/${p.id}" style="flex:1">${esc(p.titulo)}${p.numero ? `<span class="suave pequeno bloco">${esc(p.numero)}</span>` : ""}</a>
              ${etiquetaProcesso(p.status)}</li>`).join("")}</ul>`
            : `<div class="vazio">Nenhum processo.</div>`}
        </div>

        <div class="cartao">
          <div class="barra" style="margin-bottom:6px"><h2 style="margin:0">Dados</h2><span class="espaco"></span><button class="sec mini" data-editar-dados>Editar</button></div>
          <dl class="dados">${dados.map(([r, v]) => `<dt>${r}</dt><dd>${v ? esc(v) : `<span class="suave">não informado</span>`}</dd>`).join("")}</dl>
        </div>
      </div>
    </div>`;

  app.querySelectorAll("[data-copiar]").forEach((b) => (b.onclick = async () => { await navigator.clipboard.writeText(b.dataset.copiar); aviso("Copiado: " + b.dataset.copiar); }));

  // mensagens prontas
  const mensagem = (preferida) => {
    if (!mensagens.length) return aviso("Nenhum modelo de mensagem cadastrado. Crie um em Equipe e mensagens.", true);
    const inicial = Math.max(0, mensagens.findIndex((m) => preferida?.test(m.nome)));
    const d = abrirDialogo(`
      <h2>Mensagem para ${esc(c.nome.split(" ")[0])}</h2>
      ${escolha("modelo", mensagens.map((m, i) => [i, m.nome]), inicial)}
      <textarea id="texto-msg" class="mensagem-pronta" rows="7" style="width:100%"></textarea>
      <div class="barra" style="margin:0">
        ${whats ? `<a class="botao whats" id="abrir-whats" target="_blank">Abrir no WhatsApp</a>` : `<span class="suave pequeno">Cadastre o WhatsApp para abrir direto.</span>`}
        <button class="sec" id="copiar">Copiar</button>
        <span class="espaco"></span>${document.querySelector('.menu [data-secao="equipe"]').hidden ? "" : `<a href="#/equipe" class="pequeno" data-fechar>Editar modelos</a>`}
        <button class="sec" data-fechar>Fechar</button>
      </div>`);
    const txt = d.querySelector("#texto-msg"), link = d.querySelector("#abrir-whats");
    const atualizarLink = () => { if (link) link.href = `https://wa.me/${waNum(whats)}?text=${encodeURIComponent(txt.value)}`; };
    const atualizar = () => { txt.value = mensagens[+d.querySelector("[name=modelo]:checked").value].texto; atualizarLink(); };
    d.querySelector(".escolha").onchange = atualizar; txt.oninput = atualizarLink; atualizar();
    d.querySelector("#copiar").onclick = async () => { await navigator.clipboard.writeText(txt.value); aviso("Mensagem copiada. É só colar no WhatsApp."); };
  };
  document.getElementById("msg-btn").onclick = () => mensagem();
  document.getElementById("pedir-docs").onclick = async () => {
    // Os textos já vêm preenchidos do servidor: busca de novo para refletir o que acabou de ser marcado.
    mensagens.splice(0, mensagens.length, ...(await api(`/api/clientes/${id}/mensagens`)));
    mensagem(/document/i);
  };

  // documentos: marca na hora, sem redesenhar a tela
  const contarDocs = () => {
    const todos = app.querySelectorAll("[data-item]").length, ok = app.querySelectorAll("[data-item]:checked").length;
    const anel = document.getElementById("anel");
    anel.style.setProperty("--p", todos ? (ok / todos) * 100 : 100);
    anel.classList.toggle("cheio", ok === todos);
    anel.querySelector("b").textContent = ok === todos ? "✓" : `${ok}/${todos}`;
    document.getElementById("docs-texto").textContent = ok === todos ? "Tudo recebido" : todos - ok === 1 ? "Falta 1" : `Faltam ${todos - ok}`;
    document.getElementById("pedir-docs").hidden = ok === todos;
    return ok === todos && todos > 0;
  };
  contarDocs();
  app.querySelectorAll("[data-item]").forEach((el) => (el.onchange = async () => {
    try {
      await api(`/api/clientes/${id}/checklist/${el.dataset.item}`, { method: "PUT", body: { recebido: el.checked } });
      el.closest("li").querySelector(".quando").textContent = el.checked ? "hoje" : "";
      if (contarDocs() && el.checked) { festejar(document.getElementById("anel")); aviso("Documentação completa!"); }
    } catch (err) { el.checked = !el.checked; aviso(err.message, true); }
  }));
  app.querySelectorAll("[data-remover-item]").forEach((el) => (el.onclick = async () => {
    const li = el.closest("li"), nome = li.querySelector("label").textContent.trim();
    if (!(await confirmar(`Tirar "${nome}" da lista?`, "Só deste cliente.", { botao: "Tirar", perigo: true }))) return;
    try { await api(`/api/clientes/${id}/checklist/${el.dataset.removerItem}`, { method: "DELETE" }); li.remove(); contarDocs(); }
    catch (err) { aviso(err.message, true); }
  }));
  aoEnviar(document.getElementById("f-item"), async (corpo) => {
    await api(`/api/clientes/${id}/checklist`, { method: "POST", body: corpo });
    await telaCliente(id);
    document.querySelector("#f-item input").focus();
  });

  // anotações
  const fNota = document.getElementById("f-nota");
  fNota.texto.onkeydown = (e) => { if (e.key === "Enter" && (e.ctrlKey || e.metaKey)) { e.preventDefault(); fNota.requestSubmit(); } };
  aoEnviar(fNota, async (corpo) => {
    await api(`/api/clientes/${id}/anotacoes`, { method: "POST", body: corpo });
    await telaCliente(id);
    app.querySelector(".anotacao")?.classList.add("chegou");
  });
  app.querySelectorAll("[data-excluir-nota]").forEach((el) => (el.onclick = async () => {
    if (!(await confirmarExclusao("esta anotação"))) return;
    try { await api(`/api/clientes/${id}/anotacoes/${el.dataset.excluirNota}`, { method: "DELETE" }); telaCliente(id); }
    catch (err) { aviso(err.message, true); }
  }));

  // agenda e tarefas do cliente
  const deste = { clienteId: id, clienteNome: c.nome };
  app.querySelectorAll("[data-compromisso]").forEach((el) => (el.onclick = () => editarCompromisso(+el.dataset.compromisso, () => telaCliente(id))));
  app.querySelectorAll("[data-tarefa]").forEach((el) => (el.onclick = () => editarTarefa(+el.dataset.tarefa, () => telaCliente(id))));
  app.querySelectorAll("[data-concluir]").forEach((el) => (el.onchange = async () => {
    el.disabled = true;
    try { await concluirTarefa(+el.dataset.concluir, el.dataset.coluna, () => telaCliente(id)); el.closest("li").classList.add("feita"); }
    catch (err) { el.disabled = false; el.checked = false; aviso(err.message, true); }
  }));
  document.getElementById("novo-comp").onclick = () => editarCompromisso(null, () => telaCliente(id), deste);
  document.getElementById("nova-tarefa").onclick = () => editarTarefa(null, () => telaCliente(id), deste);

  // dados cadastrais
  const editarDados = () => {
    const d = abrirDialogo(`<h2>Dados de ${esc(c.nome)}</h2><form class="form">${formCliente(c)}
      <div class="acoes"><button>Salvar</button><button type="button" class="sec" data-fechar>Cancelar</button><span style="flex:1"></span>
        <button type="button" class="perigo" id="excluir">Excluir cliente</button></div></form>`);
    aoEnviar(d.querySelector("form"), async (corpo) => {
      await api(`/api/clientes/${id}`, { method: "PUT", body: corpo });
      d.close(); aviso("Cadastro salvo."); telaCliente(id);
    });
    d.querySelector("#excluir").onclick = async () => {
      if (!(await confirmarExclusao(`o cliente ${c.nome}`, "As anotações e a lista de documentos também são apagadas. Não dá para desfazer."))) return;
      try { await api(`/api/clientes/${id}`, { method: "DELETE" }); d.close(); _recentes = _recentes.filter((r) => r.tipo !== "clientes" || r.id !== id); aviso("Cliente excluído."); location.hash = "#/clientes"; }
      catch (err) { aviso(err.message, true); }
    };
  };
  app.querySelectorAll("[data-editar-dados]").forEach((b) => (b.onclick = editarDados));
}

// =====================================================================
// Agenda
// =====================================================================

const _tiposEscondidos = new Set(); // filtro da legenda, vale enquanto o app estiver aberto

rota(/^#\/agenda$/, async () => {
  const mes = (parametro("vista") ?? sessionStorage.getItem("agenda.vista")) === "mes";
  sessionStorage.setItem("agenda.vista", mes ? "mes" : "semana");
  const base = parametro("semana") ? new Date(parametro("semana") + "T00:00") : new Date(hojeIso() + "T00:00");
  const segundaDe = (d) => maisDias(d, -((d.getDay() + 6) % 7));
  const primeiro = segundaDe(mes ? new Date(base.getFullYear(), base.getMonth(), 1) : base);
  const ultimoMes = new Date(base.getFullYear(), base.getMonth() + 1, 0);
  const quantos = mes ? Math.ceil((Math.round((ultimoMes - primeiro) / 864e5) + 1) / 7) * 7 : 7;
  const dias = Array.from({ length: quantos }, (_, i) => maisDias(primeiro, i));
  const filtroResp = parametro("responsavel") ?? "";
  const [lista, membros] = await Promise.all([
    api(`/api/agenda?de=${isoDia(dias[0])}&ate=${isoDia(dias.at(-1))}${filtroResp ? "&responsavelId=" + filtroResp : ""}`),
    equipe(),
  ]);
  const link = (dia, vista = mes ? "mes" : "semana", resp = filtroResp) => `#/agenda?vista=${vista}&semana=${dia}${resp ? "&responsavel=" + resp : ""}`;
  const pular = (n) => isoDia(mes ? new Date(base.getFullYear(), base.getMonth() + n, 1) : maisDias(base, n * 7));
  const fmt = (d) => d.toLocaleDateString("pt-BR", { day: "numeric", month: "short" }).replace(".", "");
  const periodo = mes ? base.toLocaleDateString("pt-BR", { month: "long", year: "numeric" }) : `${fmt(dias[0])} a ${fmt(dias[6])}`;
  const cartaoDe = (c) => `<div class="evento ${c.tipo}" draggable="true" tabindex="0" role="button" data-compromisso="${c.id}" data-tipo="${c.tipo}" title="${esc([TIPOS_COMPROMISSO[c.tipo], c.titulo, c.clienteNome, c.local, c.responsavelNome].filter(Boolean).join(" · "))}">
      <span class="hora">${hora(c.inicio)}</span> ${esc(c.titulo)}${falhaGoogle(c)}
      ${!mes && c.clienteNome ? `<div class="suave">${esc(c.clienteNome)}</div>` : ""}${!mes ? pessoa(c.responsavelNome) : ""}</div>`;

  app.innerHTML = `
    <div class="titulo-tela"><div><h1>Agenda</h1><p>Clique num dia para marcar. Arraste um compromisso para mudar o dia.</p></div>
      <button id="novo">+ Compromisso</button></div>
    <div class="barra">
      <span class="setas"><a class="botao sec" href="${link(pular(-1))}" title="Anterior" aria-label="Anterior">‹</a><a class="botao sec" href="${link(hojeIso())}">Hoje</a><a class="botao sec" href="${link(pular(1))}" title="Próxima" aria-label="Próxima">›</a></span>
      <strong class="periodo">${periodo}</strong>
      <span class="espaco"></span>
      <div class="chips" id="vista"><button type="button" class="chip${mes ? "" : " ativo"}" data-v="semana">Semana</button><button type="button" class="chip${mes ? " ativo" : ""}" data-v="mes">Mês</button></div>
      ${sessao.membroId ? `<button type="button" class="chip${filtroResp === String(sessao.membroId) ? " ativo" : ""}" id="minhas">Só a minha</button>` : ""}
      <select id="filtro-resp" aria-label="Responsável">${opcoes(membros.map((m) => [m.id, m.nome]), filtroResp, "Todos da equipe")}</select>
    </div>
    <div class="barra legenda">${Object.entries(TIPOS_COMPROMISSO).map(([v, t]) => `<button type="button" class="chip tipo${_tiposEscondidos.has(v) ? " apagado" : ""}" style="--cor:${COR_TIPO[v]}" data-tipo-filtro="${v}" title="Mostrar ou esconder"><i></i>${t}</button>`).join("")}</div>
    <div class="semana${mes ? " mes" : ""}">
      ${mes ? ["Seg", "Ter", "Qua", "Qui", "Sex", "Sáb", "Dom"].map((d) => `<div class="nome-dia">${d}</div>`).join("") : ""}
      ${dias.map((d) => {
        const iso = isoDia(d), doDia = lista.filter((c) => c.inicio.startsWith(iso)), feriado = feriadoNacional(d);
        return `<div class="dia ${iso === hojeIso() ? "hoje" : ""}${iso < hojeIso() ? " passado" : ""}${mes && d.getMonth() !== base.getMonth() ? " fora" : ""}${d.getDay() % 6 === 0 ? " fds" : ""}" data-dia="${iso}">
          <div class="cab"><span>${mes ? "" : d.toLocaleDateString("pt-BR", { weekday: "short" }).replace(".", "")}</span><strong>${d.getDate()}</strong></div>
          ${feriado ? `<div class="feriado">${feriado}</div>` : ""}
          ${(mes ? doDia.slice(0, 3) : doDia).map(cartaoDe).join("")}
          ${mes && doDia.length > 3 ? `<a class="pequeno mais-dia" href="${link(iso, "semana")}">+ ${doDia.length - 3}</a>` : ""}</div>`;
      }).join("")}</div>`;

  pilulaDeslizante(document.getElementById("vista"));
  document.getElementById("vista").onclick = (e) => { const b = e.target.closest(".chip"); if (b) location.hash = link(isoDia(base), b.dataset.v); };
  document.getElementById("filtro-resp").onchange = (e) => (location.hash = link(isoDia(base), undefined, e.target.value));
  document.getElementById("minhas")?.addEventListener("click", () => (location.hash = link(isoDia(base), undefined, filtroResp === String(sessao.membroId) ? "" : sessao.membroId)));
  const esconder = () => app.querySelectorAll(".evento[data-tipo]").forEach((el) => (el.hidden = _tiposEscondidos.has(el.dataset.tipo)));
  esconder();
  app.querySelectorAll("[data-tipo-filtro]").forEach((b) => (b.onclick = () => {
    const t = b.dataset.tipoFiltro;
    if (!_tiposEscondidos.delete(t)) _tiposEscondidos.add(t);
    b.classList.toggle("apagado", _tiposEscondidos.has(t)); esconder();
  }));
  document.getElementById("novo").onclick = () => editarCompromisso(null, () => rotear());
  app.querySelectorAll("[data-compromisso]").forEach((el) => {
    const abrir = (e) => { e.stopPropagation(); editarCompromisso(+el.dataset.compromisso, () => rotear()); };
    el.onclick = abrir;
    el.onkeydown = (e) => { if (e.key === "Enter") abrir(e); };
  });
  let arrastado = null;
  app.querySelectorAll(".evento[draggable]").forEach((el) => {
    el.ondragstart = (e) => { arrastado = el; el.classList.add("arrastando"); e.dataTransfer.effectAllowed = "move"; };
    el.ondragend = () => { arrastado = null; el.classList.remove("arrastando"); app.querySelectorAll(".dia.alvo").forEach((x) => x.classList.remove("alvo")); };
  });
  app.querySelectorAll("[data-dia]").forEach((el) => {
    el.onclick = (e) => { if (!e.target.closest("a")) editarCompromisso(null, () => rotear(), { inicio: el.dataset.dia + "T09:00" }); };
    el.ondragover = (e) => { if (arrastado) { e.preventDefault(); el.classList.add("alvo"); } };
    el.ondragleave = (e) => { if (!el.contains(e.relatedTarget)) el.classList.remove("alvo"); };
    el.ondrop = async (e) => {
      e.preventDefault();
      if (!arrastado || arrastado.closest(".dia") === el) return;
      const id = +arrastado.dataset.compromisso;
      try {
        const c = await api(`/api/agenda/${id}`);
        const gravar = (inicio) => api(`/api/agenda/${id}`, { method: "PUT", body: { ...c, inicio } });
        await gravar(el.dataset.dia + c.inicio.slice(10));
        aviso(`${c.titulo}: ${data(el.dataset.dia)}.`, false, async () => { await gravar(c.inicio); rotear(); });
      } catch (err) { aviso(err.message, true); }
      rotear();
    };
  });
  trazerDoGoogle();
});

/** Busca no Google o que foi marcado direto lá; se mudou algo e a pessoa continua na mesma tela, redesenha. */
function trazerDoGoogle() {
  const tela = location.hash;
  api("/api/agenda/sincronizar", { method: "POST" })
    .then((n) => { if (n > 0 && location.hash === tela && !dialogo.open) rotear(); })
    .catch(() => {});
}

async function editarCompromisso(id, depois, padrao = {}) {
  const [c, membros] = await Promise.all([
    id ? api(`/api/agenda/${id}`) : Promise.resolve({ tipo: "Reuniao", inicio: hojeIso() + "T09:00", responsavelId: sessao.membroId, ...padrao }),
    equipe(),
  ]);
  const horario = c.inicio.slice(11, 16);
  const d = abrirDialogo(`
    <h2>${id ? "Compromisso" : "Novo compromisso"}</h2>
    <form class="form">
      <label class="largo">Tipo${tiposEscolha(c.tipo)}</label>
      <label class="largo">Título<input name="titulo" value="${esc(c.titulo)}" autofocus autocomplete="off"></label>
      <label>Data<input name="dia" type="date" required value="${esc(c.inicio.slice(0, 10))}">${datasRapidas("dia")}</label>
      <label>Hora<input name="hora" type="time" value="${horario === "00:00" ? "" : horario}"><span class="pequeno">Vazio = dia todo</span></label>
      <label>Responsável<select name="responsavelId" data-num>${opcoesEquipe(membros, c.responsavelId)}</select></label>
      <label class="largo">Cliente${await campoCliente(c.clienteId, c.clienteNome)}</label>
      <label class="largo">Local<input name="local" value="${esc(c.local)}" placeholder="Fórum, sala, link da videochamada…"></label>
      <label class="largo">Observações<textarea name="observacoes" rows="2">${esc(c.observacoes)}</textarea></label>
      <div class="acoes"><button>Salvar</button><button type="button" class="sec" data-fechar>Cancelar</button>
        <span style="flex:1"></span>${id ? `<button type="button" class="perigo" id="excluir">Excluir</button>` : ""}</div>
    </form>`);
  const form = d.querySelector("form");
  // Sem título, usa o tipo e o cliente ("Audiência: João Rocha"): menos uma coisa para digitar.
  const automatico = () => {
    const nome = form.querySelector(".combo-texto").value.trim();
    return TIPOS_COMPROMISSO[form.tipo.value] + (form.clienteId.value && nome ? `: ${nome}` : "");
  };
  const sugerir = () => (form.titulo.placeholder = `${automatico()} (preenchido sozinho se deixar vazio)`);
  form.addEventListener("change", (e) => {
    sugerir();
    // Prazo vale para o dia inteiro: ao escolher esse tipo num compromisso novo, limpa a hora sugerida.
    if (!id && e.target.name === "tipo" && e.target.value === "Prazo" && form.hora.value === horario) form.hora.value = "";
  });
  sugerir();
  aoEnviar(form, async ({ dia, hora: h, ...corpo }) => {
    corpo.titulo = corpo.titulo?.trim() || automatico();
    corpo.inicio = `${dia}T${h ?? "00:00"}`;
    await api(id ? `/api/agenda/${id}` : "/api/agenda", { method: id ? "PUT" : "POST", body: corpo });
    d.close(); aviso(`Marcado para ${distancia(dia)}${h ? ` às ${h}` : ""}.`); depois?.();
  });
  d.querySelector("#excluir")?.addEventListener("click", async () => {
    if (!(await confirmarExclusao("este compromisso"))) return;
    try { await api(`/api/agenda/${id}`, { method: "DELETE" }); d.close(); aviso("Compromisso excluído."); depois?.(); }
    catch (err) { aviso(err.message, true); }
  });
}

// =====================================================================
// Tarefas
// =====================================================================

const COLUNAS_TAREFA = { Hoje: "Hoje", EstaSemana: "Esta semana", MaisTarde: "Mais tarde", Feito: "Feito" };

rota(/^#\/tarefas$/, async () => {
  const filtroResp = parametro("responsavel") ?? "";
  const [lista, membros] = await Promise.all([api(`/api/tarefas${filtroResp ? "?responsavelId=" + filtroResp : ""}`), equipe()]);
  const hoje = hojeIso();
  const cores = { Hoje: "var(--destaque)", EstaSemana: "#1c7ed6", MaisTarde: "#8a90a0", Feito: "var(--ok)" };

  app.innerHTML = `
    <div class="titulo-tela"><div><h1>Tarefas</h1><p>Marque a bolinha para concluir ou arraste entre as colunas. As feitas somem depois de 14 dias.</p></div>
      <button id="nova">+ Nova tarefa</button></div>
    <div class="barra">
      <input id="busca-ficha" type="search" placeholder="Filtrar por tarefa ou cliente" size="32">
      ${sessao.membroId ? `<button type="button" class="chip${filtroResp === String(sessao.membroId) ? " ativo" : ""}" id="minhas">Só as minhas</button>` : ""}
      <select id="filtro-resp" aria-label="Responsável">${opcoes(membros.map((m) => [m.id, m.nome]), filtroResp, "Todos da equipe")}</select>
    </div>
    <div class="quadro">${Object.entries(COLUNAS_TAREFA).map(([col, titulo]) => {
      const itens = lista.filter((t) => t.coluna === col).sort((a, b) => a.ordem - b.ordem);
      return `<div class="coluna" data-coluna="${col}" style="--cor:${cores[col]}">
        <h3>${titulo}<span class="contagem">${itens.length}</span></h3>
        <div class="fichas" data-vazio="${col === "Hoje" ? "Nada para hoje" : "Solte uma tarefa aqui"}">${itens.map((t) => `
          <div class="ficha com-check ${col === "Feito" ? "feita" : ""}" draggable="true" data-id="${t.id}" tabindex="0" role="button" data-texto="${esc([t.titulo, t.clienteNome].join(" ").toLowerCase())}">
            <input type="checkbox" class="redonda" ${col === "Feito" ? "checked" : ""} aria-label="${col === "Feito" ? "Voltar para hoje" : "Concluir"}: ${esc(t.titulo)}" title="${col === "Feito" ? "Voltar para Hoje" : "Concluir"}">
            <div style="min-width:0;flex:1"><div class="titulo">${esc(t.titulo)}</div>
            ${t.clienteNome ? `<div class="linha">${esc(t.clienteNome)}</div>` : ""}
            <div class="rodape-ficha">${pessoa(t.responsavelNome)}<span class="espaco"></span>
              ${t.prazo && col !== "Feito" ? `<span class="etiqueta ${t.prazo < hoje ? "atrasada" : t.prazo === hoje ? "falta" : ""}" title="Prazo: ${data(t.prazo)}">${distancia(t.prazo)}</span>` : ""}</div></div>
          </div>`).join("")}</div>
        ${col !== "Feito" ? `<form data-nova="${col}"><input class="nova-ficha" name="titulo" placeholder="+ Nova tarefa (Enter)" autocomplete="off"></form>` : ""}
      </div>`;
    }).join("")}</div>`;

  document.getElementById("nova").onclick = () => editarTarefa(null, () => rotear());
  document.getElementById("filtro-resp").onchange = (e) =>
    (location.hash = "#/tarefas" + (e.target.value ? `?responsavel=${e.target.value}` : ""));
  document.getElementById("minhas")?.addEventListener("click", () => (location.hash = "#/tarefas" + (filtroResp === String(sessao.membroId) ? "" : `?responsavel=${sessao.membroId}`)));
  filtrarFichas(document.getElementById("busca-ficha"));
  ligarFichas((id) => editarTarefa(id, () => rotear()));
  app.querySelectorAll(".ficha .redonda").forEach((el) => (el.onchange = async () => {
    const f = el.closest(".ficha"), id = +f.dataset.id, coluna = f.closest(".coluna").dataset.coluna;
    try {
      if (el.checked) { festejar(el); f.classList.add("feita", "indo"); await concluirTarefa(id, coluna, () => rotear()); }
      else await api(`/api/tarefas/${id}/mover`, { method: "PUT", body: { coluna: "Hoje", posicao: 0 } });
      setTimeout(rotear, el.checked && !poucoMovimento() ? 420 : 0);
    } catch (err) { el.checked = !el.checked; f.classList.remove("feita", "indo"); aviso(err.message, true); }
  }));
  app.querySelectorAll("[data-nova]").forEach((f) => (f.onsubmit = async (e) => {
    e.preventDefault();
    const titulo = f.titulo.value.trim();
    if (!titulo) return;
    try { await api("/api/tarefas", { method: "POST", body: { titulo, coluna: f.dataset.nova, responsavelId: filtroResp ? +filtroResp : sessao.membroId ?? null } }); }
    catch (err) { return aviso(err.message, true); }
    await rotear();
    app.querySelector(`[data-nova="${f.dataset.nova}"] input`)?.focus(); // para anotar várias seguidas
  }));
  ligarQuadro(app, async (id, coluna, posicao) => {
    await api(`/api/tarefas/${id}/mover`, { method: "PUT", body: { coluna, posicao } });
    rotear();
  });
});

async function editarTarefa(id, depois, padrao = {}) {
  const [t, membros] = await Promise.all([id ? api(`/api/tarefas/${id}`) : Promise.resolve({ coluna: "Hoje", responsavelId: sessao.membroId, ...padrao }), equipe()]);
  const d = abrirDialogo(`
    <h2>${id ? "Tarefa" : "Nova tarefa"}</h2>
    <form class="form">
      <label class="largo">O que fazer<input name="titulo" required value="${esc(t.titulo)}" placeholder="Ex.: Ligar para João" autofocus autocomplete="off"></label>
      <label class="largo">Quando${escolha("coluna", Object.entries(COLUNAS_TAREFA).filter(([k]) => id || k !== "Feito"), t.coluna)}</label>
      <label>Prazo final (opcional)<input name="prazo" type="date" value="${esc(t.prazo)}">${datasRapidas("prazo", [[0, "Hoje"], [1, "Amanhã"], [7, "+7 dias"]])}</label>
      <label>Responsável<select name="responsavelId" data-num>${opcoesEquipe(membros, t.responsavelId)}</select></label>
      <label>Cliente${await campoCliente(t.clienteId, t.clienteNome)}</label>
      <label class="largo">Detalhes<textarea name="descricao" rows="3">${esc(t.descricao)}</textarea></label>
      <div class="acoes"><button>Salvar</button><button type="button" class="sec" data-fechar>Cancelar</button>
        <span style="flex:1"></span>${id ? `<button type="button" class="perigo" id="excluir">Excluir</button>` : ""}</div>
    </form>`);
  aoEnviar(d.querySelector("form"), async (corpo) => {
    await api(id ? `/api/tarefas/${id}` : "/api/tarefas", { method: id ? "PUT" : "POST", body: corpo });
    d.close(); aviso("Tarefa salva."); depois?.();
  });
  d.querySelector("#excluir")?.addEventListener("click", async () => {
    if (!(await confirmarExclusao("esta tarefa"))) return;
    try { await api(`/api/tarefas/${id}`, { method: "DELETE" }); d.close(); aviso("Tarefa excluída."); depois?.(); }
    catch (err) { aviso(err.message, true); }
  });
}

// =====================================================================
// Equipe e modelos de mensagem
// =====================================================================

rota(/^#\/equipe$/, async () => {
  const [membros, modelos] = await Promise.all([api("/api/equipe?incluirInativos=true"), api("/api/modelos-mensagem")]);
  app.innerHTML = `
    <h1>Equipe e mensagens</h1>
    <div class="duas">
      <div class="cartao">
        <h2>Modelos de mensagem (WhatsApp)</h2>
        <p class="suave pequeno">Use <code>{primeiro_nome}</code>, <code>{nome}</code>, <code>{documentos_pendentes}</code> e
          <code>{proximo_compromisso}</code>: o sistema preenche com os dados do cliente.</p>
        ${modelos.map((m) => `
          <form class="form" data-modelo="${m.id}" style="border-top:1px solid var(--linha);padding-top:12px;margin-top:12px">
            <label class="largo">Nome<input name="nome" required value="${esc(m.nome)}"></label>
            <label class="largo">Texto<textarea name="texto" rows="3" required>${esc(m.texto)}</textarea></label>
            <div class="acoes"><button class="sec mini">Salvar</button><button type="button" class="perigo mini" data-excluir-modelo="${m.id}">Excluir</button></div>
          </form>`).join("")}
        <form class="form" id="novo-modelo" style="border-top:1px solid var(--linha);padding-top:12px;margin-top:12px">
          <label class="largo">Novo modelo<input name="nome" required placeholder="Ex.: Lembrar da audiência"></label>
          <label class="largo"><textarea name="texto" rows="3" required placeholder="Olá, {primeiro_nome}! …"></textarea></label>
          <div class="acoes"><button>Adicionar modelo</button></div>
        </form>
      </div>
      <div>
        <div class="cartao">
          <h2>Equipe</h2>
          <p class="suave pequeno">Quem aparece como responsável em atendimentos, agenda e tarefas. Quem entra no sistema é cadastrado em <a href="#/usuarios">Usuários</a>.</p>
          <ul class="lista-simples">${membros.map((m) => `
            <li><span style="flex:1">${esc(m.nome)} ${m.ativo ? "" : '<span class="etiqueta">inativo</span>'}<br><span class="suave pequeno">${esc(m.email ?? "")}</span></span>
              <button class="sec mini" data-ativar="${m.id}">${m.ativo ? "Desativar" : "Reativar"}</button></li>`).join("")}</ul>
          <form class="barra" id="novo-membro" style="margin-top:10px">
            <input name="nome" placeholder="Nome" required style="flex:1"><input name="email" type="email" placeholder="E-mail (opcional)" style="flex:1">
            <button>Adicionar</button>
          </form>
        </div>
      </div>
    </div>`;

  app.querySelectorAll("[data-modelo]").forEach((f) => aoEnviar(f, async (corpo) => {
    await api(`/api/modelos-mensagem/${f.dataset.modelo}`, { method: "PUT", body: corpo }); aviso("Modelo salvo.");
  }));
  app.querySelectorAll("[data-excluir-modelo]").forEach((b) => (b.onclick = async () => {
    if (!(await confirmarExclusao("este modelo"))) return;
    await api(`/api/modelos-mensagem/${b.dataset.excluirModelo}`, { method: "DELETE" }); rotear();
  }));
  aoEnviar(document.getElementById("novo-modelo"), async (corpo) => { await api("/api/modelos-mensagem", { method: "POST", body: corpo }); rotear(); });
  aoEnviar(document.getElementById("novo-membro"), async (corpo) => {
    await api("/api/equipe", { method: "POST", body: { ...corpo, ativo: true } }); await equipe(true); rotear();
  });
  app.querySelectorAll("[data-ativar]").forEach((b) => (b.onclick = async () => {
    const m = membros.find((x) => x.id === +b.dataset.ativar);
    await api(`/api/equipe/${m.id}`, { method: "PUT", body: { nome: m.nome, email: m.email, ativo: !m.ativo } }); await equipe(true); rotear();
  }));
});

// =====================================================================
// Integrações (DataJud e Google Agenda)
// =====================================================================

rota(/^#\/integracoes$/, async () => {
  const i = await api("/api/integracoes");
  const d = i.dataJud, g = i.googleAgenda;
  app.innerHTML = `
    <h1>Integrações</h1>
    <div class="duas">
      <div class="cartao">
        <h2>DataJud (CNJ) <span class="etiqueta ${d.consultaAutomatica ? "ligada" : ""}">${d.consultaAutomatica ? "ligado" : "desligado"}</span></h2>
        <p>Traz os andamentos dos processos direto da base nacional do CNJ. É gratuito e não precisa de cadastro.</p>
        <ul class="lista-simples">
          <li><span style="flex:1">Processos acompanhados</span><strong>${d.processosMonitorados}</strong></li>
          <li><span style="flex:1">Processos sem número CNJ válido</span><strong>${d.processosSemNumero}</strong></li>
          <li><span style="flex:1">Com erro na última consulta</span><strong>${d.comErro}</strong></li>
          <li><span style="flex:1">Última consulta</span><strong>${d.ultimaConsulta ? dataHora(d.ultimaConsulta) : "—"}</strong></li>
        </ul>
        <p class="suave pequeno">Consulta automática todo dia a partir das ${d.horaConsulta}h, nos processos que não estão arquivados nem encerrados.
          Processo sem número CNJ não é consultado. O DataJud pode atrasar alguns dias em relação ao tribunal, e processos em segredo de justiça não aparecem.</p>
        <button class="sec" id="consultar">Consultar todos agora</button>
      </div>
      <div class="cartao">
        <h2>Google Agenda <span class="etiqueta ${g.configurado ? "ligada" : ""}">${g.configurado ? "ligado" : "não configurado"}</span></h2>
        ${g.configurado ? `
          <p>Cada compromisso criado, alterado ou excluído aqui vai na hora para a agenda do escritório no Google.
            E o que for marcado ou mudado direto nessa agenda do Google também aparece aqui (ao abrir a Agenda ou o Início,
            e sozinho a cada 10 minutos). Quem assinar essa agenda no celular recebe os lembretes do próprio Google.</p>
          <ul class="lista-simples">
            <li><span style="flex:1">Agenda</span><span class="pequeno">${esc(g.calendarioId)}</span></li>
            <li><span style="flex:1">Conta de serviço</span><span class="pequeno">${esc(g.emailContaServico ?? "—")}</span></li>
            <li><span style="flex:1">Aguardando envio</span><strong>${g.pendentes}</strong></li>
          </ul>
          ${g.ultimoErro ? `<div class="alerta">${esc(g.ultimoErro)}</div>` : ""}
          <p class="suave pequeno">Se o Google estiver fora, o compromisso fica salvo aqui e é reenviado sozinho a cada 10 minutos.
            Evento marcado no Google entra aqui como "Outro", sem cliente: abra e complete o tipo e o cliente.
            Se apagarem lá um compromisso que nasceu aqui, o sistema recria (para nenhum prazo sumir sem querer).</p>
          <button id="enviar-google">Testar e sincronizar agora</button>`
        : `
          <p>Com o Google Agenda ligado, os compromissos aparecem numa agenda compartilhada do escritório e a equipe recebe os lembretes no celular.</p>
          <ol class="passos">
            <li>No <a href="https://console.cloud.google.com/" target="_blank" rel="noopener">Google Cloud Console</a>, crie um projeto e ative a <strong>Google Calendar API</strong>.</li>
            <li>Em <em>IAM e administrador › Contas de serviço</em>, crie uma conta de serviço e gere uma <strong>chave JSON</strong>. Guarde o arquivo fora da pasta do sistema (ex.: <code>C:\\escritorio\\google-agenda.json</code>).</li>
            <li>No Google Agenda, crie a agenda do escritório. Em <em>Configurações › Compartilhar com pessoas</em>, adicione o e-mail da conta de serviço (termina em <code>iam.gserviceaccount.com</code>) com a permissão <strong>Fazer alterações nos eventos</strong>. Compartilhe também com a equipe.</li>
            <li>Copie o <strong>ID da agenda</strong> (em <em>Integrar agenda</em>).</li>
            <li>Na pasta do sistema, rode:
              <pre>dotnet user-secrets set "GoogleAgenda:ArquivoCredenciais" "C:\\escritorio\\google-agenda.json" --project src/Advocacia.Api
dotnet user-secrets set "GoogleAgenda:CalendarioId" "id-da-agenda@group.calendar.google.com" --project src/Advocacia.Api</pre>
              e reinicie o sistema. Depois volte aqui e clique em <em>Testar e enviar</em>.</li>
          </ol>`}
      </div>
    </div>`;

  document.getElementById("consultar").onclick = async (e) => {
    e.target.disabled = true; e.target.textContent = "Consultando o DataJud (alguns minutos)…";
    try {
      const r = await api("/api/andamentos/atualizar-todos", { method: "POST" });
      aviso(`${r.processos} processo(s) consultado(s): ${r.novas} andamento(s) novo(s)${r.comErro ? `, ${r.comErro} com erro` : ""}.`, r.comErro > 0);
      rotear();
    } catch (err) { aviso(err.message, true); e.target.disabled = false; e.target.textContent = "Consultar todos agora"; }
  };
  document.getElementById("enviar-google")?.addEventListener("click", async (e) => {
    e.target.disabled = true; e.target.textContent = "Sincronizando…";
    try {
      const r = await api("/api/integracoes/google-agenda/enviar-todos", { method: "POST" });
      aviso(`Conectado à agenda "${r.nomeAgenda}". ${r.enviados} de ${r.marcados} compromisso(s) enviados; ${r.recebidos} vindo(s) do Google.`);
      rotear();
    } catch (err) { aviso(err.message, true); e.target.disabled = false; e.target.textContent = "Testar e sincronizar agora"; }
  });
});
