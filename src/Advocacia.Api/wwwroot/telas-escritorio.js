// Telas do dia a dia: início, atendimentos (CRM), clientes, agenda, tarefas e equipe.
"use strict";

// =====================================================================
// Início
// =====================================================================

rota(/^#\/inicio$/, async () => {
  const [p, andamentos] = await Promise.all([api("/api/inicio"), api("/api/andamentos/novos").catch(() => [])]);
  const hoje = new Date();
  const nomeDia = hoje.toLocaleDateString("pt-BR", { weekday: "long", day: "numeric", month: "long" });
  const saudacao = hoje.getHours() < 12 ? "Bom dia" : hoje.getHours() < 18 ? "Boa tarde" : "Boa noite";

  // Próximos dias agrupados por data.
  const porDia = {};
  for (const c of p.proximosCompromissos) (porDia[c.inicio.slice(0, 10)] ??= []).push(c);
  const nomeData = (iso) => {
    const d = new Date(iso + "T12:00:00"), amanha = new Date(); amanha.setDate(amanha.getDate() + 1);
    const rotulo = d.toLocaleDateString("pt-BR", { weekday: "long", day: "2-digit", month: "2-digit" });
    return d.toDateString() === amanha.toDateString() ? `Amanhã · ${rotulo}` : rotulo;
  };
  const evento = (c) => `
    <div class="evento ${c.tipo} item-inicio" data-compromisso="${c.id}">
      <span class="hora">${hora(c.inicio)}</span>
      <div style="flex:1"><div>${esc(c.titulo)} <span class="suave pequeno">· ${TIPOS_COMPROMISSO[c.tipo]}</span>${c.googleErro ? ` <span title="Não foi para o Google Agenda: ${esc(c.googleErro)}">⚠️</span>` : ""}</div>
        ${[c.clienteNome, c.local, c.responsavelNome].some(Boolean) ? `<div class="suave pequeno">${[c.clienteNome, c.local, c.responsavelNome].filter(Boolean).map(esc).join(" · ")}</div>` : ""}</div>
    </div>`;

  const contagem = (s) => p.atendimentosPorStatus[s] ?? 0;
  const pendencias = [
    ["Atendimentos novos", contagem("Novo"), "#/atendimentos", "Novo"],
    ["Aguardando documentos", contagem("AguardandoDocumentos"), "#/atendimentos", "AguardandoDocumentos"],
    ["Propostas enviadas", contagem("PropostaEnviada"), "#/atendimentos", "PropostaEnviada"],
    ["Clientes com documentos pendentes", p.clientesComDocumentosPendentes, "#/clientes?pendentes=1", null],
  ];

  // Só contagens: valores em dinheiro ficam na Cobrança, que tem acesso restrito.
  const novosAndamentos = andamentos.reduce((t, n) => t + n.novas, 0);
  const indicadores = [
    ["Compromissos hoje", p.compromissosHoje.length, "#/agenda", p.compromissosHoje.some((c) => c.tipo === "Audiencia" || c.tipo === "Prazo")],
    ["Tarefas para hoje", p.tarefasHoje.length, "#/tarefas", false],
    ["Atendimentos novos", contagem("Novo"), "#/atendimentos", false],
    ["Próximos 7 dias", p.proximosCompromissos.length, "#/agenda", false],
    ["Andamentos novos", novosAndamentos, "#/processos", false],
  ];

  const primeiroNome = (sessao?.nome ?? "").split(" ")[0];
  app.innerHTML = `
    <div class="faixa-viva">
      <canvas aria-hidden="true"></canvas>
      <div class="barra cabecalho-inicio" style="margin:0">
      <div><h1 style="margin:0">${saudacao}${primeiroNome ? `, <span class="destaque-ouro">${esc(primeiroNome)}</span>` : ""}</h1><div class="suave">${esc(nomeDia.charAt(0).toUpperCase() + nomeDia.slice(1))}</div></div>
      <span class="espaco"></span>
      <button class="sec" id="nova-tarefa">+ Tarefa</button>
      <a class="botao sec" href="#/atendimentos?abrir=novo">+ Atendimento</a>
      <button id="novo-compromisso">+ Compromisso</button>
      </div>
    </div>

    <div class="indicadores">${indicadores.map(([rotulo, n, link, alerta]) => `
      <a class="indicador${alerta ? " urgente" : ""}" href="${link}"><div class="rotulo">${rotulo}</div><div class="numero" data-contar="${n}">${n}</div></a>`).join("")}</div>

    <div class="duas">
      <div class="cartao">
        <h2>Hoje <span class="suave pequeno">· ${p.compromissosHoje.length || "nenhum"} compromisso${p.compromissosHoje.length === 1 ? "" : "s"}</span></h2>
        ${p.compromissosHoje.length ? p.compromissosHoje.map(evento).join("") : `<div class="vazio">Nenhum compromisso hoje.</div>`}

        <h2 style="margin-top:26px">Próximos 7 dias</h2>
        ${Object.keys(porDia).length
          ? Object.entries(porDia).map(([dia, itens]) => `<div class="dia-inicio">${esc(nomeData(dia))}</div>${itens.map(evento).join("")}`).join("")
          : `<div class="vazio">Nada marcado.</div>`}
        <div style="margin-top:14px"><a href="#/agenda" class="pequeno">Abrir a agenda da semana →</a></div>
      </div>

      <div>
        <div class="cartao">
          <div class="barra" style="margin-bottom:8px"><h2 style="margin:0">Tarefas de hoje</h2><span class="espaco"></span>
            <a class="pequeno" href="#/tarefas">Quadro →</a></div>
          ${p.tarefasHoje.length ? `<ul class="lista-simples">${p.tarefasHoje.map((t) => `
            <li><input type="checkbox" data-concluir="${t.id}" title="Concluir">
              <div><div>${esc(t.titulo)}</div>${[t.responsavelNome, t.clienteNome].some(Boolean) ? `<div class="suave pequeno">${[t.responsavelNome, t.clienteNome].filter(Boolean).map(esc).join(" · ")}</div>` : ""}</div></li>`).join("")}</ul>`
            : `<div class="vazio">Nenhuma tarefa para hoje.</div>`}
        </div>

        ${andamentos.length ? `
        <div class="cartao">
          <h2>Andamentos novos <span class="suave pequeno">· DataJud</span></h2>
          <ul class="lista-simples">${andamentos.map((n) => `
            <li><a href="#/processos/${n.processoId}" style="flex:1;text-decoration:none"><div>${esc(n.titulo)} <span class="etiqueta nova">${n.novas} novo${n.novas > 1 ? "s" : ""}</span></div>
              <div class="suave pequeno">${esc(n.clienteNome)} · ${new Date(n.ultimaData).toLocaleDateString("pt-BR")}: ${esc(n.ultimaNome)}</div></a></li>`).join("")}</ul>
        </div>` : ""}

        <div class="cartao">
          <h2>Pendências</h2>
          <ul class="lista-simples pendencias">${pendencias.map(([rotulo, n, link, status]) => `
            <li><a href="${link}" class="${n ? "" : "zerado"}">
              <span style="flex:1">${status ? pontoStatus(status) : ""}${rotulo}</span><strong>${n}</strong></a></li>`).join("")}</ul>
        </div>
      </div>
    </div>`;
  redeViva(app.querySelector(".faixa-viva canvas"));

  document.getElementById("novo-compromisso").onclick = () => editarCompromisso(null, () => rotear());
  document.getElementById("nova-tarefa").onclick = () => editarTarefa(null, () => rotear(), { coluna: "Hoje" });
  app.querySelectorAll("[data-compromisso]").forEach((el) => (el.onclick = () => editarCompromisso(+el.dataset.compromisso, () => rotear())));
  app.querySelectorAll("[data-concluir]").forEach((el) => (el.onchange = async () => {
    await api(`/api/tarefas/${el.dataset.concluir}/mover`, { method: "PUT", body: { coluna: "Feito", posicao: 0 } });
    aviso("Tarefa concluída.");
    el.closest("li").classList.add("feita");
    el.disabled = true;
  }));
  contarAte(app);
  trazerDoGoogle();
});

/** Números dos indicadores sobem de 0 até o valor (só enfeite; respeita quem pediu menos movimento). */
function contarAte(raiz) {
  if (matchMedia("(prefers-reduced-motion: reduce)").matches) return;
  raiz.querySelectorAll("[data-contar]").forEach((el) => {
    const alvo = +el.dataset.contar;
    if (!alvo) return;
    const inicio = performance.now();
    const passo = (t) => {
      const f = Math.min(1, (t - inicio) / 600);
      el.textContent = Math.round(alvo * (1 - Math.pow(1 - f, 3)));
      if (f < 1) requestAnimationFrame(passo);
    };
    requestAnimationFrame(passo);
  });
}

function itemAgenda(c, comDia = false) {
  const quando = comDia ? new Date(c.inicio).toLocaleDateString("pt-BR", { weekday: "short", day: "2-digit", month: "2-digit" }) + " " : "";
  return `<li data-compromisso="${c.id}" style="cursor:pointer">
    <span class="hora">${quando}${hora(c.inicio)}</span>
    <div><div>${esc(c.titulo)} <span class="etiqueta">${TIPOS_COMPROMISSO[c.tipo]}</span>${c.googleErro ? ` <span title="Não foi para o Google Agenda: ${esc(c.googleErro)}">⚠️</span>` : ""}</div>
      <div class="suave pequeno">${[c.clienteNome, c.local, c.responsavelNome].filter(Boolean).map(esc).join(" · ")}</div></div></li>`;
}

// =====================================================================
// Atendimentos (CRM)
// =====================================================================

rota(/^#\/atendimentos$/, async () => {
  const [lista, membros] = await Promise.all([api("/api/atendimentos"), equipe()]);
  const filtroResp = parametro("responsavel") ?? "";
  const visiveis = filtroResp ? lista.filter((a) => String(a.responsavelId) === filtroResp) : lista;

  app.innerHTML = `
    <h1>Atendimentos</h1>
    <div class="barra">
      <button onclick="editarAtendimento(null)">+ Novo atendimento</button>
      <select id="filtro-resp">${opcoes(membros.map((m) => [m.id, m.nome]), filtroResp, "Todos os responsáveis")}</select>
      <span class="espaco"></span>
      <span class="suave pequeno">Arraste as fichas para mudar o status.</span>
    </div>
    <div class="quadro">
      ${Object.entries(STATUS_ATENDIMENTO).map(([s, info]) => {
        const itens = visiveis.filter((a) => a.status === s);
        return `<div class="coluna" data-coluna="${s}">
          <h3>${pontoStatus(s)}${info.rotulo}<span class="contagem">${itens.length}</span></h3>
          <div class="fichas">${itens.map((a) => `
            <div class="ficha" draggable="true" data-id="${a.id}">
              <div class="titulo">${esc(a.nome)}</div>
              <div class="linha">${[a.area, a.origem].filter(Boolean).map(esc).join(" · ")}</div>
              ${a.telefone ? `<div class="linha">${foneFmt(a.telefone)}</div>` : ""}
              ${a.responsavelNome ? `<div class="linha">👤 ${esc(a.responsavelNome)}</div>` : ""}
              ${a.clienteId ? `<div class="linha"><a href="#/clientes/${a.clienteId}" onclick="event.stopPropagation()">Ver cadastro do cliente</a></div>` : ""}
            </div>`).join("")}</div>
        </div>`;
      }).join("")}
    </div>`;

  document.getElementById("filtro-resp").onchange = (e) =>
    (location.hash = "#/atendimentos" + (e.target.value ? `?responsavel=${e.target.value}` : ""));
  app.querySelectorAll(".ficha").forEach((f) => (f.onclick = () => editarAtendimento(+f.dataset.id)));
  ligarQuadro(app, async (id, status) => {
    const a = lista.find((x) => x.id === id);
    if (a.status === status) return;
    await api(`/api/atendimentos/${id}/status`, { method: "PUT", body: { status } });
    if (status === "ClienteFechado" && !a.clienteId && confirm(`${a.nome} fechou! Criar o cadastro de cliente agora?`))
      return converterAtendimento(id);
    rotear();
  });

  const abrir = parametro("abrir");
  if (abrir) editarAtendimento(+abrir);
});

async function editarAtendimento(id) {
  const [a, membros] = await Promise.all([id ? api(`/api/atendimentos/${id}`) : Promise.resolve({ status: "Novo" }), equipe()]);
  const d = abrirDialogo(`
    <h2>${id ? esc(a.nome) : "Novo atendimento"}</h2>
    <form class="form" id="f-atend">
      <label class="duplo">Nome<input name="nome" required value="${esc(a.nome)}" autofocus></label>
      <label>Telefone / WhatsApp<input name="telefone" value="${esc(foneFmt(a.telefone))}" placeholder="(51) 99999-0000"></label>
      <label>Área<select name="area">${opcoesLista(AREAS, a.area)}</select></label>
      <label>Origem<select name="origem">${opcoesLista(ORIGENS, a.origem)}</select></label>
      <label>Status<select name="status">${opcoes(Object.entries(STATUS_ATENDIMENTO).map(([k, v]) => [k, v.rotulo]), a.status)}</select></label>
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
    if (location.hash.startsWith("#/atendimentos")) { history.replaceState(history.state, "", "#/atendimentos"); rotear(); }
  });
  d.querySelector("#converter")?.addEventListener("click", () => { d.close(); converterAtendimento(id); });
  d.querySelector("#excluir")?.addEventListener("click", async () => {
    if (!confirm(`Excluir o atendimento de ${a.nome}?`)) return;
    await api(`/api/atendimentos/${id}`, { method: "DELETE" });
    d.close(); aviso("Atendimento excluído."); rotear();
  });
}

async function converterAtendimento(id) {
  try {
    const c = await api(`/api/atendimentos/${id}/converter`, { method: "POST" });
    aviso("Cliente criado com o checklist de documentos.");
    location.hash = `#/clientes/${c.id}`;
  } catch (err) { aviso(err.message, true); rotear(); }
}

// =====================================================================
// Clientes
// =====================================================================

rota(/^#\/clientes$/, async () => {
  const soPendentes = parametro("pendentes") === "1";
  app.innerHTML = `
    <h1>Clientes</h1>
    <div class="barra">
      <input id="busca" placeholder="Filtrar por nome, CPF ou telefone" size="36">
      <label class="pequeno"><input type="checkbox" id="pendentes" ${soPendentes ? "checked" : ""}> Só com documentos pendentes</label>
      <span class="espaco"></span>
      <button onclick="location.hash='#/clientes/novo'">+ Novo cliente</button>
    </div>
    <div id="lista"></div>`;
  const carregar = async () => {
    const termo = document.getElementById("busca").value;
    const pend = document.getElementById("pendentes").checked;
    const p = await api(`/api/clientes?tamanho=200&busca=${encodeURIComponent(termo)}${pend ? "&pendentes=true" : ""}`);
    document.getElementById("lista").innerHTML = p.itens.length === 0
      ? `<div class="cartao vazio">Nenhum cliente${termo || pend ? " encontrado" : " cadastrado ainda"}.</div>`
      : `<table><tr><th>Nome</th><th>WhatsApp / Telefone</th><th>CPF/CNPJ</th><th>Processos</th><th>Documentos</th></tr>
        ${p.itens.map((c) => `<tr class="link" onclick="location.hash='#/clientes/${c.id}'">
          <td>${esc(c.nome)}</td><td>${foneFmt(c.whatsApp || c.telefone)}</td><td>${docFmt(c.cpfCnpj)}</td>
          <td>${c.processos || ""}</td>
          <td>${c.documentosPendentes ? `<span class="etiqueta">${c.documentosPendentes} pendente(s)</span>` : `<span class="suave">✓ completo</span>`}</td></tr>`).join("")}</table>
        ${p.total > p.itens.length ? `<p class="suave">Mostrando ${p.itens.length} de ${p.total}. Use o filtro.</p>` : ""}`;
  };
  let t;
  document.getElementById("busca").oninput = () => { clearTimeout(t); t = setTimeout(carregar, 250); };
  document.getElementById("pendentes").onchange = carregar;
  await carregar();
});

rota(/^#\/clientes\/novo$/, () => telaCliente(null));
rota(/^#\/clientes\/(\d+)$/, (id) => telaCliente(+id));

function formCliente(c) {
  return `
    <label class="duplo">Nome completo<input name="nome" required value="${esc(c.nome)}"></label>
    <label>CPF ou CNPJ<input name="cpfCnpj" value="${esc(docFmt(c.cpfCnpj))}"></label>
    <label>RG<input name="rg" value="${esc(c.rg)}"></label>
    <label>Data de nascimento<input name="dataNascimento" type="date" value="${esc(c.dataNascimento)}"></label>
    <label>E-mail<input name="email" type="email" value="${esc(c.email)}"></label>
    <label>WhatsApp<input name="whatsApp" value="${esc(foneFmt(c.whatsApp))}" placeholder="(51) 99999-0000"></label>
    <label>Telefone<input name="telefone" value="${esc(foneFmt(c.telefone))}"></label>
    <label>Endereço<input name="endereco" value="${esc(c.endereco)}"></label>
    <label class="largo">Observações<textarea name="observacoes" rows="2">${esc(c.observacoes)}</textarea></label>`;
}

async function telaCliente(id) {
  if (!id) {
    app.innerHTML = `
      <h1>Novo cliente</h1>
      <form class="cartao form" id="form">${formCliente({})}
        <div class="acoes"><button>Salvar</button><button type="button" class="sec" onclick="history.back()">Voltar</button>
          <span class="suave pequeno">O checklist de documentos (RG, CPF, comprovante, procuração, contrato, CNIS) é criado junto.</span></div>
      </form>`;
    aoEnviar(document.getElementById("form"), async (corpo) => {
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
  const recebidos = c.checklist.filter((i) => i.recebido).length;
  const pct = c.checklist.length ? Math.round((recebidos / c.checklist.length) * 100) : 100;
  const whats = c.whatsApp || c.telefone;

  app.innerHTML = `
    <div class="barra">
      <h1 style="margin:0">${esc(c.nome)}</h1>
      <span class="espaco"></span>
      ${whats ? `<a class="botao whats" target="_blank" href="https://wa.me/${waNum(whats)}">📱 WhatsApp</a>` : ""}
      ${temFinanceiro() ? `<a class="botao sec" href="#/cobranca?cliente=${c.id}">Cobrança</a>` : ""}
      <button class="sec" id="msg-btn">Copiar mensagem</button>
    </div>
    <p class="suave" style="margin-top:-6px">${[foneFmt(whats), docFmt(c.cpfCnpj), c.email].filter(Boolean).map(esc).join(" · ") || "Sem contato cadastrado"}</p>

    <div class="duas">
      <div>
        <div class="cartao">
          <h2>Anotações</h2>
          <form id="f-nota" class="barra" style="align-items:flex-start">
            <textarea name="texto" rows="2" style="flex:1" placeholder="Ex.: Cliente ligou dizendo que fará perícia dia 12." required></textarea>
            <button>Anotar</button>
          </form>
          ${c.anotacoes.length ? c.anotacoes.map((a) => `
            <div class="anotacao">
              <div class="meta"><span>${dataHora(a.criadaEm)}</span>${a.autor ? `<span>· ${esc(a.autor)}</span>` : ""}
                <span style="flex:1"></span><button class="sec mini" data-excluir-nota="${a.id}">Excluir</button></div>
              <p>${esc(a.texto)}</p>
            </div>`).join("") : `<div class="vazio">Nenhuma anotação ainda.</div>`}
        </div>

        <div class="cartao">
          <div class="barra" style="margin-bottom:6px"><h2 style="margin:0">Agenda e tarefas</h2><span class="espaco"></span>
            <button class="sec mini" id="novo-comp">+ Compromisso</button>
            <button class="sec mini" id="nova-tarefa">+ Tarefa</button></div>
          ${agenda.length ? `<ul class="lista-simples">${agenda.map((x) => itemAgenda(x, true)).join("")}</ul>` : `<div class="suave pequeno">Nenhum compromisso marcado.</div>`}
          ${tarefas.filter((t) => t.coluna !== "Feito").map((t) => `<div class="pequeno" style="padding:6px 0;border-top:1px solid var(--linha)">☐ ${esc(t.titulo)}
            <span class="suave">· ${{ Hoje: "hoje", EstaSemana: "esta semana", MaisTarde: "mais tarde" }[t.coluna]}${t.responsavelNome ? " · " + esc(t.responsavelNome) : ""}</span></div>`).join("")}
        </div>

        <details class="cartao" id="dados">
          <summary style="cursor:pointer"><strong>Dados cadastrais</strong></summary>
          <form class="form" id="form" style="margin-top:14px">${formCliente(c)}
            <div class="acoes"><button>Salvar alterações</button><span style="flex:1"></span>
              <button type="button" class="perigo" id="excluir">Excluir cliente</button></div>
          </form>
        </details>
      </div>

      <div>
        <div class="cartao">
          <h2>Documentos (${recebidos}/${c.checklist.length})</h2>
          <div class="progresso"><div style="width:${pct}%"></div></div>
          <ul class="checklist">${c.checklist.map((i) => `
            <li><input type="checkbox" data-item="${i.id}" ${i.recebido ? "checked" : ""}>
              <span class="${i.recebido ? "ok" : ""}">${esc(i.nome)}</span>
              ${i.recebido && i.recebidoEm ? `<span class="suave pequeno">${data(i.recebidoEm)}</span>` : ""}
              <button class="sec mini remover" data-remover-item="${i.id}" title="Remover da lista">✕</button></li>`).join("")}</ul>
          <form id="f-item" class="barra" style="margin:10px 0 0">
            <input name="nome" placeholder="Outro documento (ex.: laudo médico)" style="flex:1" required>
            <button class="sec">Adicionar</button>
          </form>
        </div>

        <div class="cartao">
          <div class="barra" style="margin-bottom:6px"><h2 style="margin:0">Processos</h2><span class="espaco"></span>
            <a class="botao sec mini" href="#/processos/novo?cliente=${id}">+ Processo</a></div>
          ${c.processos.length ? `<ul class="lista-simples">${c.processos.map((p) => `
            <li><a href="#/processos/${p.id}">${esc(p.titulo)}</a><span class="suave pequeno">${esc(p.numero ?? "")}</span>
              <span class="etiqueta" style="margin-left:auto">${statusProcesso(p.status)}</span></li>`).join("")}</ul>`
            : `<div class="suave pequeno">Nenhum processo.</div>`}
        </div>
      </div>
    </div>`;

  // mensagens prontas
  document.getElementById("msg-btn").onclick = () => {
    const d = abrirDialogo(`
      <h2>Mensagem para ${esc(c.nome.split(" ")[0])}</h2>
      <select id="modelo" style="width:100%">${mensagens.map((m, i) => `<option value="${i}">${esc(m.nome)}</option>`).join("")}</select>
      <textarea id="texto-msg" class="mensagem-pronta" rows="6" style="width:100%"></textarea>
      <div class="barra" style="margin:0">
        <button id="copiar">Copiar mensagem</button>
        ${whats ? `<a class="botao whats" id="abrir-whats" target="_blank">Abrir no WhatsApp</a>` : `<span class="suave pequeno">Cadastre o WhatsApp para abrir direto.</span>`}
        <span class="espaco"></span><a href="#/equipe" class="pequeno" data-fechar>Editar modelos</a>
        <button class="sec" data-fechar>Fechar</button>
      </div>`);
    const sel = d.querySelector("#modelo"), txt = d.querySelector("#texto-msg"), link = d.querySelector("#abrir-whats");
    const atualizar = () => { txt.value = mensagens[+sel.value].texto; atualizarLink(); };
    const atualizarLink = () => { if (link) link.href = `https://wa.me/${waNum(whats)}?text=${encodeURIComponent(txt.value)}`; };
    sel.onchange = atualizar; txt.oninput = atualizarLink; atualizar();
    d.querySelector("#copiar").onclick = async () => { await navigator.clipboard.writeText(txt.value); aviso("Mensagem copiada. É só colar no WhatsApp."); };
  };

  // checklist
  app.querySelectorAll("[data-item]").forEach((el) => (el.onchange = async () => {
    await api(`/api/clientes/${id}/checklist/${el.dataset.item}`, { method: "PUT", body: { recebido: el.checked } });
    telaCliente(id);
  }));
  app.querySelectorAll("[data-remover-item]").forEach((el) => (el.onclick = async () => {
    await api(`/api/clientes/${id}/checklist/${el.dataset.removerItem}`, { method: "DELETE" });
    telaCliente(id);
  }));
  aoEnviar(document.getElementById("f-item"), async (corpo) => {
    await api(`/api/clientes/${id}/checklist`, { method: "POST", body: corpo });
    telaCliente(id);
  });

  // anotações
  aoEnviar(document.getElementById("f-nota"), async (corpo) => {
    await api(`/api/clientes/${id}/anotacoes`, { method: "POST", body: corpo });
    telaCliente(id);
  });
  app.querySelectorAll("[data-excluir-nota]").forEach((el) => (el.onclick = async () => {
    if (!confirm("Excluir esta anotação?")) return;
    await api(`/api/clientes/${id}/anotacoes/${el.dataset.excluirNota}`, { method: "DELETE" });
    telaCliente(id);
  }));

  // agenda e tarefas do cliente
  app.querySelectorAll("[data-compromisso]").forEach((el) => (el.onclick = () => editarCompromisso(+el.dataset.compromisso, () => telaCliente(id))));
  document.getElementById("novo-comp").onclick = () => editarCompromisso(null, () => telaCliente(id), { clienteId: id });
  document.getElementById("nova-tarefa").onclick = () => editarTarefa(null, () => telaCliente(id), { clienteId: id });

  // dados cadastrais
  aoEnviar(document.getElementById("form"), async (corpo) => {
    await api(`/api/clientes/${id}`, { method: "PUT", body: corpo });
    aviso("Cadastro salvo."); telaCliente(id);
  });
  document.getElementById("excluir").onclick = async () => {
    if (!confirm(`Excluir o cliente ${c.nome}? Anotações e checklist serão apagados.`)) return;
    try { await api(`/api/clientes/${id}`, { method: "DELETE" }); aviso("Cliente excluído."); location.hash = "#/clientes"; }
    catch (err) { aviso(err.message, true); }
  };
}

/** Lista de clientes para os campos "Cliente" (até 200, por nome). */
async function opcoesClientes(atual) {
  const p = await api("/api/clientes?tamanho=200");
  return opcoes(p.itens.map((c) => [c.id, c.nome]), atual, "— sem cliente —");
}

// =====================================================================
// Agenda
// =====================================================================

rota(/^#\/agenda$/, async () => {
  const base = parametro("semana") ? new Date(parametro("semana") + "T00:00") : new Date();
  const segunda = new Date(base); segunda.setDate(base.getDate() - ((base.getDay() + 6) % 7)); segunda.setHours(0, 0, 0, 0);
  const dias = [...Array(7)].map((_, i) => { const d = new Date(segunda); d.setDate(segunda.getDate() + i); return d; });
  const filtroResp = parametro("responsavel") ?? "";
  const [lista, membros] = await Promise.all([
    api(`/api/agenda?de=${isoDia(dias[0])}&ate=${isoDia(dias[6])}${filtroResp ? "&responsavelId=" + filtroResp : ""}`),
    equipe(),
  ]);
  const semanaDe = (desloc) => { const d = new Date(segunda); d.setDate(d.getDate() + desloc); return isoDia(d); };
  const link = (semana) => `#/agenda?semana=${semana}${filtroResp ? "&responsavel=" + filtroResp : ""}`;
  const fmt = (d) => d.toLocaleDateString("pt-BR", { day: "numeric", month: "short" });

  app.innerHTML = `
    <h1>Agenda</h1>
    <div class="barra">
      <a class="botao sec" href="${link(semanaDe(-7))}">‹ Semana anterior</a>
      <a class="botao sec" href="${link(isoDia(new Date()))}">Hoje</a>
      <a class="botao sec" href="${link(semanaDe(7))}">Próxima semana ›</a>
      <strong style="font-family:var(--serifa);font-size:18px;font-weight:400">${fmt(dias[0])} – ${fmt(dias[6])}</strong>
      <span class="espaco"></span>
      <select id="filtro-resp">${opcoes(membros.map((m) => [m.id, m.nome]), filtroResp, "Todos da equipe")}</select>
      <button id="novo">+ Compromisso</button>
    </div>
    <div class="semana">${dias.map((d) => {
      const iso = isoDia(d);
      const doDia = lista.filter((c) => c.inicio.startsWith(iso));
      return `<div class="dia ${iso === hojeIso() ? "hoje" : ""}" data-dia="${iso}">
        <div class="cab"><span>${d.toLocaleDateString("pt-BR", { weekday: "short" })}</span><strong>${d.getDate()}</strong></div>
        ${doDia.map((c) => `<div class="evento ${c.tipo}" data-compromisso="${c.id}" title="${esc(TIPOS_COMPROMISSO[c.tipo])}">
          <span class="hora">${hora(c.inicio)}</span> ${esc(c.titulo)}
          ${c.clienteNome ? `<div class="suave">${esc(c.clienteNome)}</div>` : ""}
          ${c.responsavelNome ? `<div class="suave">👤 ${esc(c.responsavelNome)}</div>` : ""}</div>`).join("")}
      </div>`;
    }).join("")}</div>
    <p class="suave pequeno">Clique em um dia vazio para marcar um compromisso nele.
      Cores: <span style="color:#a4161a">■</span> audiência <span style="color:#e8a317">■</span> perícia
      <span style="color:#1c7ed6">■</span> reunião <span style="color:#2f9e44">■</span> retorno <span style="color:#7b4fd1">■</span> prazo</p>`;

  document.getElementById("filtro-resp").onchange = (e) =>
    (location.hash = `#/agenda?semana=${isoDia(segunda)}${e.target.value ? "&responsavel=" + e.target.value : ""}`);
  document.getElementById("novo").onclick = () => editarCompromisso(null, () => rotear());
  app.querySelectorAll("[data-compromisso]").forEach((el) => (el.onclick = (e) => { e.stopPropagation(); editarCompromisso(+el.dataset.compromisso, () => rotear()); }));
  app.querySelectorAll("[data-dia]").forEach((el) => (el.onclick = () => editarCompromisso(null, () => rotear(), { inicio: el.dataset.dia + "T09:00" })));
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
    id ? api(`/api/agenda/${id}`) : Promise.resolve({ tipo: "Reuniao", inicio: hojeIso() + "T09:00", ...padrao }),
    equipe(),
  ]);
  const d = abrirDialogo(`
    <h2>${id ? "Compromisso" : "Novo compromisso"}</h2>
    <form class="form">
      <label class="duplo">Título<input name="titulo" required value="${esc(c.titulo)}" placeholder="Ex.: Audiência de instrução"></label>
      <label>Tipo<select name="tipo">${opcoes(Object.entries(TIPOS_COMPROMISSO), c.tipo)}</select></label>
      <label>Data e hora<input name="inicio" type="datetime-local" required value="${esc(c.inicio.slice(0, 16))}"></label>
      <label>Cliente<select name="clienteId" data-num>${await opcoesClientes(c.clienteId)}</select></label>
      <label>Responsável<select name="responsavelId" data-num>${opcoesEquipe(membros, c.responsavelId)}</select></label>
      <label class="largo">Local<input name="local" value="${esc(c.local)}" placeholder="Fórum, sala, link da videochamada…"></label>
      <label class="largo">Observações<textarea name="observacoes" rows="3">${esc(c.observacoes)}</textarea></label>
      <div class="acoes"><button>Salvar</button><button type="button" class="sec" data-fechar>Cancelar</button>
        <span style="flex:1"></span>${id ? `<button type="button" class="perigo" id="excluir">Excluir</button>` : ""}</div>
    </form>`);
  aoEnviar(d.querySelector("form"), async (corpo) => {
    await api(id ? `/api/agenda/${id}` : "/api/agenda", { method: id ? "PUT" : "POST", body: corpo });
    d.close(); aviso("Compromisso salvo."); depois?.();
  });
  d.querySelector("#excluir")?.addEventListener("click", async () => {
    if (!confirm("Excluir este compromisso?")) return;
    await api(`/api/agenda/${id}`, { method: "DELETE" });
    d.close(); aviso("Compromisso excluído."); depois?.();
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

  app.innerHTML = `
    <h1>Tarefas</h1>
    <div class="barra">
      <select id="filtro-resp">${opcoes(membros.map((m) => [m.id, m.nome]), filtroResp, "Todos da equipe")}</select>
      <span class="espaco"></span><span class="suave pequeno">Arraste para reorganizar. Tarefas feitas somem depois de 14 dias.</span>
    </div>
    <div class="quadro">${Object.entries(COLUNAS_TAREFA).map(([col, titulo]) => {
      const itens = lista.filter((t) => t.coluna === col).sort((a, b) => a.ordem - b.ordem);
      return `<div class="coluna" data-coluna="${col}">
        <h3>${titulo}<span class="contagem">${itens.length}</span></h3>
        <div class="fichas">${itens.map((t) => `
          <div class="ficha ${col === "Feito" ? "feita" : ""}" draggable="true" data-id="${t.id}">
            <div class="titulo">${esc(t.titulo)}</div>
            ${t.clienteNome ? `<div class="linha">${esc(t.clienteNome)}</div>` : ""}
            ${t.prazo ? `<div class="linha ${col !== "Feito" && t.prazo < hoje ? "atrasada" : ""}">Prazo: ${data(t.prazo)}</div>` : ""}
            ${t.responsavelNome ? `<div class="linha">👤 ${esc(t.responsavelNome)}</div>` : ""}
          </div>`).join("")}</div>
        ${col !== "Feito" ? `<form data-nova="${col}"><input class="nova-ficha" name="titulo" placeholder="+ Nova tarefa (Enter)"></form>` : ""}
      </div>`;
    }).join("")}</div>`;

  document.getElementById("filtro-resp").onchange = (e) =>
    (location.hash = "#/tarefas" + (e.target.value ? `?responsavel=${e.target.value}` : ""));
  app.querySelectorAll(".ficha").forEach((f) => (f.onclick = () => editarTarefa(+f.dataset.id, () => rotear())));
  app.querySelectorAll("[data-nova]").forEach((f) => (f.onsubmit = async (e) => {
    e.preventDefault();
    const titulo = f.titulo.value.trim();
    if (!titulo) return;
    await api("/api/tarefas", { method: "POST", body: { titulo, coluna: f.dataset.nova, responsavelId: filtroResp ? +filtroResp : null } });
    rotear();
  }));
  ligarQuadro(app, async (id, coluna, posicao) => {
    await api(`/api/tarefas/${id}/mover`, { method: "PUT", body: { coluna, posicao } });
    rotear();
  });
});

async function editarTarefa(id, depois, padrao = {}) {
  const [t, membros] = await Promise.all([id ? api(`/api/tarefas/${id}`) : Promise.resolve({ coluna: "Hoje", ...padrao }), equipe()]);
  const d = abrirDialogo(`
    <h2>${id ? "Tarefa" : "Nova tarefa"}</h2>
    <form class="form">
      <label class="largo">O que fazer<input name="titulo" required value="${esc(t.titulo)}" placeholder="Ex.: Ligar para João"></label>
      <label>Quando<select name="coluna">${opcoes(Object.entries(COLUNAS_TAREFA), t.coluna)}</select></label>
      <label>Prazo<input name="prazo" type="date" value="${esc(t.prazo)}"></label>
      <label>Responsável<select name="responsavelId" data-num>${opcoesEquipe(membros, t.responsavelId)}</select></label>
      <label class="largo">Cliente<select name="clienteId" data-num>${await opcoesClientes(t.clienteId)}</select></label>
      <label class="largo">Detalhes<textarea name="descricao" rows="3">${esc(t.descricao)}</textarea></label>
      <div class="acoes"><button>Salvar</button><button type="button" class="sec" data-fechar>Cancelar</button>
        <span style="flex:1"></span>${id ? `<button type="button" class="perigo" id="excluir">Excluir</button>` : ""}</div>
    </form>`);
  aoEnviar(d.querySelector("form"), async (corpo) => {
    await api(id ? `/api/tarefas/${id}` : "/api/tarefas", { method: id ? "PUT" : "POST", body: corpo });
    d.close(); aviso("Tarefa salva."); depois?.();
  });
  d.querySelector("#excluir")?.addEventListener("click", async () => {
    await api(`/api/tarefas/${id}`, { method: "DELETE" });
    d.close(); aviso("Tarefa excluída."); depois?.();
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
    if (!confirm("Excluir este modelo?")) return;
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
