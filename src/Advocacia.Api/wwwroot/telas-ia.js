// Telas de processos (com documentos) e do assistente de IA: agentes e conversas.
"use strict";

// =====================================================================
// Processos
// =====================================================================


const tabelaProcessos = (itens, comCliente = false, novidades = {}) => itens.length === 0
  ? `<div class="cartao vazio">Nenhum processo.</div>`
  : `<table><tr><th>Título</th><th>Número</th>${comCliente ? "<th>Cliente</th>" : ""}<th>Área</th><th>Status</th></tr>
    ${itens.map((p) => `<tr class="link" onclick="location.hash='#/processos/${p.id}'">
      <td>${esc(p.titulo)}${novidades[p.id] ? ` <span class="etiqueta nova">${novidades[p.id]} andamento${novidades[p.id] > 1 ? "s" : ""} novo${novidades[p.id] > 1 ? "s" : ""}</span>` : ""}</td><td>${esc(p.numero ?? "")}</td>${comCliente ? `<td>${esc(p.clienteNome)}</td>` : ""}
      <td>${esc(p.area ?? "")}</td><td><span class="etiqueta">${statusProcesso(p.status)}</span></td></tr>`).join("")}</table>`;

rota(/^#\/processos$/, async () => {
  app.innerHTML = `
    <h1>Processos</h1>
    <div class="barra">
      <input id="busca" placeholder="Filtrar por título, número, parte ou cliente" size="40">
      <select id="status">${opcoes(Object.entries(STATUS_PROCESSO), "", "Todos os status")}</select>
      <span class="espaco"></span>
      <button class="sec" id="atualizar-todos" title="Consulta no DataJud todos os processos em andamento">Buscar andamentos</button>
      <button onclick="location.hash='#/processos/novo'">+ Novo processo</button>
    </div>
    <div id="lista"></div>`;
  const carregar = async () => {
    const termo = document.getElementById("busca").value, status = document.getElementById("status").value;
    const [p, novos] = await Promise.all([
      api(`/api/processos?tamanho=100&busca=${encodeURIComponent(termo)}${status ? "&status=" + status : ""}`),
      api("/api/andamentos/novos"),
    ]);
    const novidades = Object.fromEntries(novos.map((n) => [n.processoId, n.novas]));
    document.getElementById("lista").innerHTML = tabelaProcessos(p.itens, true, novidades);
  };
  document.getElementById("atualizar-todos").onclick = async (e) => {
    e.target.disabled = true; e.target.textContent = "Consultando o DataJud (alguns minutos)…";
    try {
      const r = await api("/api/andamentos/atualizar-todos", { method: "POST" });
      aviso(`${r.processos} processo(s) consultado(s): ${r.novas} andamento(s) novo(s)${r.comErro ? `, ${r.comErro} com erro (veja no processo)` : ""}.`, r.comErro > 0);
      await carregar();
    } catch (err) { aviso(err.message, true); }
    finally { e.target.disabled = false; e.target.textContent = "Buscar andamentos"; }
  };
  let t;
  document.getElementById("busca").oninput = () => { clearTimeout(t); t = setTimeout(carregar, 300); };
  document.getElementById("status").onchange = carregar;
  await carregar();
});

/** Andamentos do DataJud na ficha do processo. */
async function carregarAndamentos(id, dados = null, todos = false) {
  const caixa = document.getElementById("andamentos");
  if (!caixa) return;
  const a = dados ?? await api(`/api/processos/${id}/andamentos?limite=${todos ? 1000 : 30}`);
  const dia = (iso) => new Date(iso).toLocaleDateString("pt-BR");
  const GRAUS = { G1: "1º grau", G2: "2º grau", JE: "Juizado Especial", TR: "Turma Recursal", SUP: "Tribunal Superior", TRU: "Turma Regional de Uniformização", TNU: "Turma Nacional de Uniformização" };
  const cabecalho = [a.tribunalDataJud, a.classeJudicial, a.orgaoJulgador].filter(Boolean).map(esc).join(" · ");
  caixa.innerHTML = `
    <div class="cartao">
      <div class="barra" style="margin-bottom:4px">
        <h2 style="margin:0">Andamentos <span class="suave" style="font-size:14px">· DataJud (CNJ)</span></h2>
        <span class="espaco"></span>
        ${a.numeroValido ? `<button class="sec mini" id="buscar-andamentos">Buscar atualizações</button>` : ""}
      </div>
      ${cabecalho ? `<p class="pequeno" style="margin:2px 0">${cabecalho}</p>` : ""}
      ${!a.numeroValido
        ? `<p class="suave">Preencha o <strong>número CNJ</strong> do processo (20 dígitos, ex.: 5001234-12.2026.4.04.7100) e salve para acompanhar os andamentos automaticamente.</p>`
        : `<p class="suave pequeno" style="margin:2px 0 8px">${a.consultadoEm ? `Última consulta: ${dataHora(a.consultadoEm)}.` : "Ainda não consultado."}
            O sistema consulta sozinho todo dia de manhã. O DataJud pode atrasar alguns dias em relação ao tribunal.</p>`}
      ${a.erro ? `<div class="alerta">${esc(a.erro)}</div>` : ""}
      ${a.itens.length ? `<ul class="lista-simples andamentos">${a.itens.map((m) => `
          <li class="${m.nova ? "nova" : ""}"><span class="hora">${dia(m.dataHora)}</span>
            <div><div>${esc(m.nome)} ${m.nova ? '<span class="etiqueta nova">novo</span>' : ""}</div>
              ${m.complemento || m.grau ? `<div class="suave pequeno">${[m.complemento, GRAUS[m.grau] ?? m.grau].filter(Boolean).map(esc).join(" · ")}</div>` : ""}</div></li>`).join("")}</ul>
          ${a.total > a.itens.length ? `<button class="sec mini" id="ver-todos-andamentos">Ver todos (${a.total})</button>` : ""}`
        : a.numeroValido && a.consultadoEm && !a.erro ? `<div class="vazio">Nenhum andamento encontrado.</div>` : ""}
    </div>`;

  caixa.querySelector("#ver-todos-andamentos")?.addEventListener("click", () => carregarAndamentos(id, null, true));
  caixa.querySelector("#buscar-andamentos")?.addEventListener("click", async (e) => {
    e.target.disabled = true; e.target.textContent = "Consultando o DataJud (pode levar até 1 minuto)…";
    try {
      const r = await api(`/api/processos/${id}/andamentos/atualizar`, { method: "POST" });
      if (r.erro) aviso(r.erro, true);
      else aviso(r.novas ? `${r.novas} andamento(s) novo(s).` : a.consultadoEm ? "Nenhum andamento novo." : `${r.andamentos.total} andamento(s) importado(s).`);
      await carregarAndamentos(id, r.andamentos, todos);
    } catch (err) { aviso(err.message, true); e.target.disabled = false; e.target.textContent = "Buscar atualizações"; }
  });
  // Quem abriu o processo viu os andamentos novos: marca como vistos (o destaque fica até sair da tela).
  if (a.novas > 0) api(`/api/processos/${id}/andamentos/lidas`, { method: "POST" }).catch(() => {});
}

rota(/^#\/processos\/novo$/, () => telaProcesso(null));
rota(/^#\/processos\/(\d+)$/, (id) => telaProcesso(+id));

async function telaProcesso(id) {
  const clientePre = parametro("cliente");
  const [p, agentes, conversas] = await Promise.all([
    id ? api(`/api/processos/${id}`) : Promise.resolve({ clienteId: clientePre ? +clientePre : null, status: "Ativo" }),
    id ? api("/api/agentes") : Promise.resolve([]),
    id ? api(`/api/conversas?processoId=${id}`) : Promise.resolve([]),
  ]);

  app.innerHTML = `
    <h1>${id ? esc(p.titulo) : "Novo processo"}</h1>
    ${id ? `<p class="suave" style="margin-top:-12px">Cliente: <a href="#/clientes/${p.clienteId}">${esc(p.clienteNome)}</a></p>` : ""}
    <form class="cartao form" id="form">
      <label class="duplo">Título<input name="titulo" required value="${esc(p.titulo)}" placeholder="Ex.: Aposentadoria por invalidez – INSS"></label>
      <label>Cliente<select name="clienteId" required data-num>${await opcoesClientes(p.clienteId)}</select></label>
      <label>Número (CNJ)<input name="numero" value="${esc(p.numero)}" placeholder="0000000-00.0000.0.00.0000"></label>
      <label>Área<select name="area">${opcoesLista(AREAS, p.area)}</select></label>
      <label>Tribunal / Vara<input name="tribunal" value="${esc(p.tribunal)}"></label>
      <label>Parte contrária<input name="parteContraria" value="${esc(p.parteContraria)}"></label>
      <label>Status<select name="status">${opcoes(Object.entries(STATUS_PROCESSO), p.status)}</select></label>
      <label class="largo">Observações<textarea name="observacoes" rows="3">${esc(p.observacoes)}</textarea></label>
      <div class="acoes">
        <button>Salvar</button>
        <button type="button" class="sec" onclick="history.back()">Voltar</button>
        ${id ? `<span style="flex:1"></span><button type="button" class="perigo" id="excluir">Excluir processo</button>` : ""}
      </div>
    </form>
    ${id ? `
      <div id="andamentos"></div>
      <h2>Assistente IA sobre este processo</h2>
      <div class="cartao barra">
        <select id="agente">${agentes.map((a) => `<option value="${a.id}">${esc(a.nome)}</option>`).join("")}</select>
        <button id="conversar">Iniciar conversa</button>
        ${conversas.length ? `<span class="espaco"></span><span class="pequeno">Conversas anteriores:
          ${conversas.map((c) => `<a href="#/conversas/${c.id}">${esc(c.agenteNome)} (${data(c.criadaEm)})</a>`).join(", ")}</span>` : ""}
      </div>

      <h2>Documentos</h2>
      <div class="barra">
        <input type="file" id="arquivos" multiple accept=".pdf,.txt,.md">
        <button class="sec" id="enviar">Enviar arquivos</button>
      </div>
      ${p.documentos.length === 0 ? `<div class="cartao vazio">Nenhum documento. Envie os PDFs do processo para o assistente poder ler.</div>`
        : `<table><tr><th>Nome</th><th>Tipo</th><th>Tamanho</th><th>Enviado em</th><th></th></tr>
          ${p.documentos.map((d) => `<tr>
            <td>${d.tipo === "Minuta" ? `<a href="#/documentos/${d.id}">${esc(d.nome)}</a>` : `<a href="/api/documentos/${d.id}/conteudo" target="_blank">${esc(d.nome)}</a>`}</td>
            <td><span class="etiqueta">${d.tipo === "Minuta" ? "Minuta (IA)" : "Arquivo"}</span></td>
            <td>${tamanho(d.tamanho)}</td><td>${dataHora(d.criadoEm)}</td>
            <td><button class="perigo mini" data-excluir-doc="${d.id}">Excluir</button></td></tr>`).join("")}</table>`}` : ""}`;

  aoEnviar(document.getElementById("form"), async (corpo) => {
    const salvo = await api(id ? `/api/processos/${id}` : "/api/processos", { method: id ? "PUT" : "POST", body: corpo });
    aviso("Processo salvo.");
    if (!id) location.hash = `#/processos/${salvo.id}`; else telaProcesso(id);
  });
  if (!id) return;
  carregarAndamentos(id);

  document.getElementById("excluir").onclick = async () => {
    if (!confirm("Excluir o processo e todos os documentos dele?")) return;
    try { await api(`/api/processos/${id}`, { method: "DELETE" }); aviso("Processo excluído."); location.hash = "#/processos"; }
    catch (err) { aviso(err.message, true); }
  };
  document.getElementById("conversar").onclick = async () => {
    try {
      const c = await api("/api/conversas", { method: "POST", body: { agenteId: +document.getElementById("agente").value, processoId: id } });
      location.hash = `#/conversas/${c.id}`;
    } catch (err) { aviso(err.message, true); }
  };
  document.getElementById("enviar").onclick = async (e) => {
    const arquivos = document.getElementById("arquivos").files;
    if (!arquivos.length) return aviso("Escolha um ou mais arquivos.", true);
    const fd = new FormData();
    for (const f of arquivos) fd.append("arquivosEnviados", f);
    e.target.disabled = true;
    try { await api(`/api/processos/${id}/documentos`, { method: "POST", body: fd }); aviso("Documentos enviados."); telaProcesso(id); }
    catch (err) { aviso(err.message, true); e.target.disabled = false; }
  };
  app.querySelectorAll("[data-excluir-doc]").forEach((b) => (b.onclick = async () => {
    if (!confirm("Excluir este documento?")) return;
    try { await api(`/api/documentos/${b.dataset.excluirDoc}`, { method: "DELETE" }); telaProcesso(id); }
    catch (err) { aviso(err.message, true); }
  }));
}

rota(/^#\/documentos\/(\d+)$/, async (idTexto) => {
  const id = +idTexto;
  const d = await api(`/api/documentos/${id}/minuta`);
  app.innerHTML = `
    <h1>${esc(d.nome)}</h1>
    <div class="barra">
      <span class="etiqueta">Rascunho gerado pelo assistente — revisar antes de usar</span>
      <span class="espaco"></span>
      <button class="sec" id="copiar">Copiar texto</button>
      <a class="botao sec" href="/api/documentos/${id}/conteudo">Baixar .txt</a>
      <a class="botao sec" href="#/processos/${d.processoId}">Voltar ao processo</a>
    </div>
    <div class="cartao minuta">${esc(d.conteudo)}</div>`;
  document.getElementById("copiar").onclick = async () => { await navigator.clipboard.writeText(d.conteudo); aviso("Texto copiado."); };
});

// =====================================================================
// Agentes
// =====================================================================

rota(/^#\/agentes$/, async () => {
  const agentes = await api("/api/agentes?incluirInativos=true");
  app.innerHTML = `
    <h1>Agentes</h1>
    <div class="barra"><span class="suave">Cada agente é um assistente com instruções próprias. Ajuste as instruções ao jeito do escritório.</span>
      <span class="espaco"></span>${ehAdmin() ? `<button onclick="location.hash='#/agentes/novo'">+ Novo agente</button>` : ""}</div>
    <div class="agentes">${agentes.filter((a) => a.ativo || ehAdmin()).map((a) => `
      <div class="cartao">
        <strong>${esc(a.nome)} ${a.ativo ? "" : '<span class="etiqueta">inativo</span>'}</strong>
        <p>${esc(a.descricao ?? "")}</p>
        <div class="barra" style="margin:0">
          ${a.ativo ? `<button data-conversar="${a.id}">Conversar</button>` : ""}
          ${ehAdmin() ? `<a class="botao sec" href="#/agentes/${a.id}">Editar</a>` : ""}
        </div>
      </div>`).join("")}</div>`;
  app.querySelectorAll("[data-conversar]").forEach((b) => (b.onclick = async () => {
    try {
      const c = await api("/api/conversas", { method: "POST", body: { agenteId: +b.dataset.conversar } });
      location.hash = `#/conversas/${c.id}`;
    } catch (err) { aviso(err.message, true); }
  }));
});

rota(/^#\/agentes\/novo$/, () => telaAgente(null));
rota(/^#\/agentes\/(\d+)$/, (id) => telaAgente(+id));

async function telaAgente(id) {
  const a = id ? await api(`/api/agentes/${id}`) : { modelo: "claude-opus-5-5", esforco: "medium", ativo: true };
  const modelos = [["claude-opus-5-5", "Claude Opus 5.5 (recomendado)"], ["claude-sonnet-5-5", "Claude Sonnet 5.5 (mais barato)"], ["claude-haiku-5-5", "Claude Haiku 5.5 (mais rápido)"]];
  const esforcos = [["low", "Baixo (rápido e barato)"], ["medium", "Médio"], ["high", "Alto"], ["xhigh", "Muito alto"], ["max", "Máximo (mais lento e caro)"]];
  app.innerHTML = `
    <h1>${id ? esc(a.nome) : "Novo agente"}</h1>
    <form class="cartao form" id="form">
      <label>Nome<input name="nome" required value="${esc(a.nome)}"></label>
      <label class="duplo">Descrição<input name="descricao" value="${esc(a.descricao)}"></label>
      <label class="largo">Instruções (como o agente deve trabalhar)
        <textarea name="instrucoes" rows="12" required>${esc(a.instrucoes)}</textarea></label>
      <label>Modelo<select name="modelo">${opcoes(modelos, a.modelo)}</select></label>
      <label>Esforço de raciocínio<select name="esforco">${opcoes(esforcos, a.esforco)}</select></label>
      <label><span><input type="checkbox" name="ativo" ${a.ativo ? "checked" : ""}> Ativo</span></label>
      <div class="acoes">
        <button>Salvar</button>
        <a class="botao sec" href="#/agentes">Voltar</a>
      </div>
    </form>
    <p class="suave pequeno">Mudanças valem para conversas novas; as já abertas mantêm as instruções com que começaram.</p>`;
  const form = document.getElementById("form");
  aoEnviar(form, async (corpo) => {
    corpo.ativo = form.ativo.checked;
    await api(id ? `/api/agentes/${id}` : "/api/agentes", { method: id ? "PUT" : "POST", body: corpo });
    aviso("Agente salvo."); location.hash = "#/agentes";
  });
}

// =====================================================================
// Conversas
// =====================================================================

rota(/^#\/conversas$/, async () => {
  const conversas = await api("/api/conversas");
  app.innerHTML = `
    <h1>Conversas</h1>
    ${conversas.length === 0 ? `<div class="cartao vazio">Nenhuma conversa ainda. Comece pela tela de <a href="#/agentes">Agentes</a> ou de um processo.</div>`
      : `<table><tr><th>Título</th><th>Agente</th><th>Processo</th><th>Início</th></tr>
        ${conversas.map((c) => `<tr class="link" onclick="location.hash='#/conversas/${c.id}'">
          <td>${esc(c.titulo)}</td><td>${esc(c.agenteNome)}</td><td>${esc(c.processoTitulo ?? "—")}</td><td>${dataHora(c.criadaEm)}</td></tr>`).join("")}</table>`}`;
});

rota(/^#\/conversas\/(\d+)$/, async (idTexto) => {
  const id = +idTexto;
  const c = await api(`/api/conversas/${id}`);
  const proc = c.processoId ? await api(`/api/processos/${c.processoId}`) : null;

  app.innerHTML = `
    <div class="chat">
      <div class="chat-topo">
        <h1>${esc(c.titulo)}</h1>
        ${c.resumida ? `<small class="suave" title="Para a conversa não ficar cara e lenta, o começo dela foi resumido. O agente continua sabendo do que se trata.">começo resumido</small>` : ""}
        <span style="flex:1"></span>
        ${proc ? `<a href="#/processos/${proc.id}">Abrir processo</a>` : ""}
        <button class="perigo mini" id="excluir">Excluir conversa</button>
      </div>
      <div class="mensagens" id="msgs"></div>
      <form class="envio" id="form">
        ${proc && proc.documentos.length ? `<div class="anexos"><span>Anexar à mensagem:</span>
          ${proc.documentos.map((d) => `<label><input type="checkbox" value="${d.id}">${esc(d.nome)}</label>`).join("")}</div>` : ""}
        <textarea id="texto" placeholder="Ex.: Resuma o processo e liste os prazos em aberto." required></textarea>
        <div class="barra" style="margin:0">
          <small class="suave">Enter envia · Shift+Enter quebra linha. O assistente também consulta clientes, processos e documentos por conta própria.</small>
          <span class="espaco"></span><button id="botao">Enviar</button>
        </div>
      </form>
    </div>`;

  const msgs = document.getElementById("msgs");
  const adicionar = (papel, texto, meta = "") => {
    const div = document.createElement("div");
    div.className = "msg " + papel;
    div.innerHTML = (papel === "assistant" ? markdown(texto) : esc(texto)) + (meta ? `<div class="meta">${esc(meta)}</div>` : "");
    msgs.appendChild(div);
    msgs.scrollTop = msgs.scrollHeight;
    return div;
  };
  /** O agente pediu confirmação antes de gravar ("Posso lançar?"): botões para responder com um clique. */
  const botoesConfirmar = (div) => {
    const barra = document.createElement("div");
    barra.className = "confirmar";
    barra.innerHTML = `<button type="button" class="mini">✓ Confirmar e lançar</button><button type="button" class="sec mini">Alterar</button>`;
    const [sim, alterar] = barra.querySelectorAll("button");
    sim.onclick = () => { barra.remove(); texto.value = "Pode lançar"; document.getElementById("form").requestSubmit(); };
    alterar.onclick = () => { barra.remove(); texto.value = ""; texto.placeholder = "O que precisa mudar?"; texto.focus(); };
    div.appendChild(barra);
  };
  const pedeConfirmacao = (t) => /posso lan[cç]ar\??\s*$/i.test(t.trim().replace(/[*_]/g, ""));

  if (c.mensagens.length === 0) adicionar("assistant", `Olá! Sou o agente **${c.agenteNome}**. Como posso ajudar?`);
  c.mensagens.forEach((m) => adicionar(m.papel, m.texto));

  var texto = document.getElementById("texto");
  const ultima = c.mensagens.at(-1);
  if (ultima?.papel === "assistant" && pedeConfirmacao(ultima.texto)) botoesConfirmar(msgs.lastElementChild);
  texto.onkeydown = (e) => { if (e.key === "Enter" && !e.shiftKey) { e.preventDefault(); document.getElementById("form").requestSubmit(); } };
  texto.focus();

  document.getElementById("form").onsubmit = async (e) => {
    e.preventDefault();
    const conteudo = texto.value.trim();
    if (!conteudo) return;
    const anexos = [...app.querySelectorAll(".anexos input:checked")].map((i) => +i.value);
    const botao = document.getElementById("botao");
    botao.disabled = true;
    adicionar("user", conteudo + (anexos.length ? `\n📎 ${anexos.length} documento(s) anexado(s)` : ""));
    texto.value = "";
    msgs.querySelectorAll(".confirmar").forEach((b) => b.remove());
    const pensando = document.createElement("div");
    pensando.className = "trabalhando";
    pensando.innerHTML = `<span class="pontos"><i></i><i></i><i></i></span> ${esc(c.agenteNome)} está trabalhando… <span class="pequeno">(documentos grandes podem levar alguns minutos)</span>`;
    msgs.appendChild(pensando);
    msgs.scrollTop = msgs.scrollHeight;
    try {
      const r = await api(`/api/conversas/${id}/mensagens`, { method: "POST", body: { texto: conteudo, documentoIds: anexos } });
      pensando.remove();
      const usadas = [...new Set(r.ferramentasUsadas)];
      const div = adicionar("assistant", r.resposta.texto, usadas.length ? "Consultou: " + usadas.join(", ") : "");
      if (pedeConfirmacao(r.resposta.texto)) { botoesConfirmar(div); msgs.scrollTop = msgs.scrollHeight; }
      if (usadas.includes("criar_cobranca")) aviso("Cobrança lançada.");
      if (usadas.includes("registrar_pagamento")) aviso("Pagamento registrado.");
      atualizarIndicadorIa();
      app.querySelectorAll(".anexos input:checked").forEach((i) => (i.checked = false));
      if (usadas.includes("salvar_minuta")) aviso("Minuta salva nos documentos do processo.");
    } catch (err) {
      pensando.remove();
      adicionar("assistant", "⚠️ " + err.message);
      atualizarIndicadorIa();
      texto.value = conteudo;
    } finally { botao.disabled = false; }
  };
  document.getElementById("excluir").onclick = async () => {
    if (!confirm("Excluir esta conversa?")) return;
    await api(`/api/conversas/${id}`, { method: "DELETE" });
    location.hash = "#/conversas";
  };
});
