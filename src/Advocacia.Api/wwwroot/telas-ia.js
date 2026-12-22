// Telas de processos (com documentos) e do assistente de IA: agentes e conversas.
"use strict";

// =====================================================================
// Processos
// =====================================================================

const TOM_PROCESSO = { Ativo: "ligada", AguardandoCliente: "falta", AguardandoParteContraria: "nova", Suspenso: "", Arquivado: "", Encerrado: "" };
const etiquetaProcesso = (s) => `<span class="etiqueta sem-sinal ${TOM_PROCESSO[s] ?? ""}">${statusProcesso(s)}</span>`;

const tabelaProcessos = (itens, comCliente = false, novidades = {}, filtrando = false) => itens.length === 0
  ? (filtrando ? telaVazia("processo", "Nada encontrado", "Tente outro pedaço do título, do número ou do nome do cliente.")
    : telaVazia("processo", "Nenhum processo ainda", "Com o número do CNJ, os andamentos chegam sozinhos.", `<a class="botao" href="#/processos/novo">+ Novo processo</a>`))
  : `<table><tr><th>Título</th><th>Número</th>${comCliente ? "<th>Cliente</th>" : ""}<th>Área</th><th>Situação</th></tr>
    ${itens.map((p) => `<tr class="link" data-ir="#/processos/${p.id}">
      <td><a class="forte" href="#/processos/${p.id}">${esc(p.titulo)}</a>${novidades[p.id] ? ` <span class="etiqueta nova">${novidades[p.id]} andamento${novidades[p.id] > 1 ? "s" : ""} novo${novidades[p.id] > 1 ? "s" : ""}</span>` : ""}</td><td>${esc(p.numero ?? "")}</td>${comCliente ? `<td>${esc(p.clienteNome)}</td>` : ""}
      <td>${esc(p.area ?? "")}</td><td>${etiquetaProcesso(p.status)}</td></tr>`).join("")}</table>`;

rota(/^#\/processos$/, async () => {
  app.innerHTML = `
    <div class="titulo-tela"><div><h1>Processos</h1><p>Os andamentos são consultados sozinhos toda manhã no DataJud (CNJ).</p></div>
      <a class="botao" href="#/processos/novo">+ Novo processo</a></div>
    <div class="barra">
      <input id="busca" type="search" placeholder="Filtrar por título, número, parte ou cliente" size="40">
      <select id="status">${opcoes(Object.entries(STATUS_PROCESSO), "", "Todas as situações")}</select>
      <span class="espaco"></span>
      <button class="sec" id="atualizar-todos" title="Consulta no DataJud todos os processos em andamento">Buscar andamentos</button>
    </div>
    <div id="lista"></div>`;
  const carregar = async () => {
    const termo = document.getElementById("busca").value, status = document.getElementById("status").value;
    const [p, novos] = await Promise.all([
      api(`/api/processos?tamanho=100&busca=${encodeURIComponent(termo)}${status ? "&status=" + status : ""}`),
      api("/api/andamentos/novos"),
    ]);
    const novidades = Object.fromEntries(novos.map((n) => [n.processoId, n.novas]));
    const lista = document.getElementById("lista");
    if (lista) lista.innerHTML = tabelaProcessos(p.itens, true, novidades, !!(termo || status));
  };
  ligarLinhas(document.getElementById("lista"));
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

const formProcesso = async (p) => `
  <label class="duplo">Título<input name="titulo" required value="${esc(p.titulo)}" placeholder="Ex.: Aposentadoria por invalidez, INSS" autofocus autocomplete="off"></label>
  <label>Cliente${await campoCliente(p.clienteId, p.clienteNome, true)}</label>
  <label>Número (CNJ)<input name="numero" value="${esc(p.numero)}" placeholder="0000000-00.0000.0.00.0000" data-mascara="cnj" inputmode="numeric"></label>
  <label>Tribunal / Vara<input name="tribunal" value="${esc(p.tribunal)}"></label>
  <label>Parte contrária<input name="parteContraria" value="${esc(p.parteContraria)}"></label>
  <label>Área<select name="area">${opcoesLista(AREAS, p.area)}</select></label>
  <label>Situação<select name="status">${opcoes(Object.entries(STATUS_PROCESSO), p.status)}</select></label>
  <label class="largo">Observações<textarea name="observacoes" rows="3">${esc(p.observacoes)}</textarea></label>`;

async function telaProcesso(id) {
  if (!id) {
    const cliente = parametro("cliente");
    app.innerHTML = `
      <div class="titulo-tela"><div><h1>Novo processo</h1><p>Com o número do CNJ preenchido, os andamentos chegam sozinhos todo dia.</p></div></div>
      <form class="cartao form" id="form">${await formProcesso({ clienteId: cliente ? +cliente : null, status: "Ativo" })}
        <div class="acoes"><button>Salvar</button><button type="button" class="sec" onclick="history.back()">Cancelar</button></div></form>`;
    const form = document.getElementById("form");
    form.titulo.focus();
    aoEnviar(form, async (corpo) => {
      const salvo = await api("/api/processos", { method: "POST", body: corpo });
      aviso("Processo salvo."); location.hash = `#/processos/${salvo.id}`;
    });
    return;
  }

  const [p, agentes, conversas] = await Promise.all([api(`/api/processos/${id}`), api("/api/agentes"), api(`/api/conversas?processoId=${id}`)]);
  lembrarVisto("processos", id, p.titulo);
  const dados = [["Área", p.area], ["Tribunal / Vara", p.tribunal], ["Parte contrária", p.parteContraria], ["Observações", p.observacoes]];
  app.innerHTML = `
    <div class="cartao quem">
      <span class="bola grande tom-processo">${icone("processo")}</span>
      <div class="quem-texto"><h1>${esc(p.titulo)}</h1>
        <div class="contatos"><a class="contato" href="#/clientes/${p.clienteId}">${icone("cliente")}${esc(p.clienteNome)}</a>
          ${p.numero ? `<button type="button" class="contato" id="copiar-numero" title="Copiar o número">${icone("copiar")}${esc(p.numero)}</button>`
            : `<button type="button" class="contato falta" data-editar>${icone("editar")}Preencher o número CNJ</button>`}</div></div>
      <div class="barra" style="margin:0">
        <select id="situacao-processo" aria-label="Situação do processo" title="Situação do processo">${opcoes(Object.entries(STATUS_PROCESSO), p.status)}</select>
        <button class="sec" id="prazo-processo">${icone("prazo")}Prazo</button>
        <button class="sec" data-editar>${icone("editar")}Editar</button>
      </div>
    </div>
    <div class="duas">
      <div>
        <div id="andamentos"></div>
        <div class="cartao">
          <h2>Documentos</h2>
          <label class="soltar" id="soltar"><input type="file" id="arquivos" multiple accept=".pdf,.txt,.md">
            ${icone("enviar")}<span><strong>Solte os arquivos aqui</strong> ou clique para escolher</span><small>PDF, TXT ou MD. O assistente consegue ler o que for enviado.</small></label>
          ${p.documentos.length ? `<ul class="lista-simples docs">${p.documentos.map((d) => `<li>
            <span class="tipo-doc${d.tipo === "Minuta" ? " minuta-ia" : ""}">${d.tipo === "Minuta" ? icone("ia") : icone("documento")}</span>
            <a style="flex:1;min-width:0" ${d.tipo === "Minuta" ? `href="#/documentos/${d.id}"` : `href="/api/documentos/${d.id}/conteudo" target="_blank"`}>${esc(d.nome)}
              <span class="suave pequeno bloco">${d.tipo === "Minuta" ? "Minuta da IA, revisar antes de usar" : tamanho(d.tamanho)} · ${dataHora(d.criadoEm)}</span></a>
            <button class="perigo mini" data-excluir-doc="${d.id}" data-nome="${esc(d.nome)}">Excluir</button></li>`).join("")}</ul>` : ""}
        </div>
      </div>
      <div>
        <div class="cartao">
          <h2>Pergunte ao assistente</h2>
          <p class="suave pequeno" style="margin-top:-6px">Ele já entra na conversa sabendo deste processo.</p>
          <div class="agentes-lista">${agentes.map((a) => `<button type="button" class="sec" data-agente="${a.id}" title="${esc(a.descricao ?? "")}">${icone("ia")}${esc(a.nome)}</button>`).join("")}</div>
          ${conversas.length ? `<h3 class="sub">Conversas anteriores</h3><ul class="lista-simples">${conversas.map((c) => `<li><a href="#/conversas/${c.id}" style="flex:1">${esc(c.agenteNome)}</a><span class="suave pequeno">${data(c.criadaEm)}</span></li>`).join("")}</ul>` : ""}
        </div>
        <div class="cartao">
          <div class="barra" style="margin-bottom:6px"><h2 style="margin:0">Dados</h2><span class="espaco"></span><button class="sec mini" data-editar>Editar</button></div>
          <dl class="dados">${dados.map(([r, v]) => `<dt>${r}</dt><dd>${v ? esc(v) : `<span class="suave">não informado</span>`}</dd>`).join("")}</dl>
        </div>
      </div>
    </div>`;
  carregarAndamentos(id);

  document.getElementById("copiar-numero")?.addEventListener("click", async () => { await navigator.clipboard.writeText(p.numero); aviso("Número copiado."); });
  document.getElementById("prazo-processo").onclick = () => calcularPrazo({ titulo: `Prazo: ${p.titulo}`.slice(0, 200), clienteId: p.clienteId, clienteNome: p.clienteNome });
  const sit = document.getElementById("situacao-processo");
  let situacaoAtual = p.status;
  const gravarSituacao = (status) => api(`/api/processos/${id}`, { method: "PUT", body: { ...p, status } }).then(() => { situacaoAtual = status; });
  sit.onchange = async () => {
    const antes = situacaoAtual;
    try {
      await gravarSituacao(sit.value);
      aviso(`Situação: ${statusProcesso(sit.value).toLowerCase()}.`, false, async () => { await gravarSituacao(antes); if (sit.isConnected) sit.value = antes; });
    } catch (err) { sit.value = antes; aviso(err.message, true); }
  };
  app.querySelectorAll("[data-editar]").forEach((b) => (b.onclick = async () => {
    const d = abrirDialogo(`<h2>Editar processo</h2><form class="form">${await formProcesso({ ...p, status: situacaoAtual })}
      <div class="acoes"><button>Salvar</button><button type="button" class="sec" data-fechar>Cancelar</button><span style="flex:1"></span>
        <button type="button" class="perigo" id="excluir">Excluir processo</button></div></form>`);
    aoEnviar(d.querySelector("form"), async (corpo) => {
      await api(`/api/processos/${id}`, { method: "PUT", body: corpo });
      d.close(); aviso("Processo salvo."); telaProcesso(id);
    });
    d.querySelector("#excluir").onclick = async () => {
      if (!(await confirmarExclusao("este processo", "Todos os documentos dele também são apagados. Não dá para desfazer."))) return;
      try { await api(`/api/processos/${id}`, { method: "DELETE" }); d.close(); _recentes = _recentes.filter((r) => r.tipo !== "processos" || r.id !== id); aviso("Processo excluído."); location.hash = "#/processos"; }
      catch (err) { aviso(err.message, true); }
    };
  }));
  app.querySelectorAll("[data-agente]").forEach((b) => (b.onclick = async () => {
    b.disabled = true;
    try {
      const c = await api("/api/conversas", { method: "POST", body: { agenteId: +b.dataset.agente, processoId: id } });
      location.hash = `#/conversas/${c.id}`;
    } catch (err) { b.disabled = false; aviso(err.message, true); }
  }));

  // documentos: escolheu ou soltou, já envia
  const soltar = document.getElementById("soltar"), campo = document.getElementById("arquivos");
  const enviar = async (arquivos) => {
    const bons = [...arquivos].filter((f) => /\.(pdf|txt|md)$/i.test(f.name)), ruins = arquivos.length - bons.length;
    if (ruins) aviso(`${plural(ruins, "arquivo ignorado", "arquivos ignorados")}: só PDF, TXT ou MD.`, true);
    if (!bons.length) return;
    const fd = new FormData();
    bons.forEach((f) => fd.append("arquivosEnviados", f));
    soltar.classList.add("enviando"); campo.disabled = true;
    soltar.querySelector("span").textContent = `Enviando ${plural(bons.length, "arquivo", "arquivos")}…`;
    try { await api(`/api/processos/${id}/documentos`, { method: "POST", body: fd }); aviso(plural(bons.length, "documento enviado.", "documentos enviados.")); }
    catch (err) { aviso(err.message, true); }
    if (soltar.isConnected) telaProcesso(id);
  };
  campo.onchange = () => enviar(campo.files);
  soltar.ondragover = (e) => { e.preventDefault(); soltar.classList.add("alvo"); };
  soltar.ondragleave = () => soltar.classList.remove("alvo");
  soltar.ondrop = (e) => { e.preventDefault(); soltar.classList.remove("alvo"); if (!campo.disabled) enviar(e.dataTransfer.files); };
  app.querySelectorAll("[data-excluir-doc]").forEach((b) => (b.onclick = async () => {
    if (!(await confirmarExclusao(b.dataset.nome))) return;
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
    <div class="titulo-tela"><div><h1>Agentes</h1><p>Cada agente é um assistente treinado para um tipo de trabalho. Escolha um e escreva como falaria com um colega.</p></div>
      ${ehAdmin() ? `<button onclick="location.hash='#/agentes/novo'">+ Novo agente</button>` : ""}</div>
    <div class="agentes">${agentes.filter((a) => a.ativo || ehAdmin()).map((a) => `
      <div class="cartao">
        <span class="bola tom-processo">${icone("ia")}</span>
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
    <div class="titulo-tela"><div><h1>Conversas</h1><p>Tudo o que já foi perguntado aos agentes.</p></div><a class="botao" href="#/agentes">+ Nova conversa</a></div>
    ${conversas.length === 0 ? telaVazia("ia", "Nenhuma conversa ainda", "Escolha um agente, ou abra um processo e pergunte por lá.", `<a class="botao" href="#/agentes">Ver os agentes</a>`)
      : `<table><tr><th>Título</th><th>Agente</th><th>Processo</th><th>Início</th></tr>
        ${conversas.map((c) => `<tr class="link" data-ir="#/conversas/${c.id}">
          <td><a class="forte" href="#/conversas/${c.id}">${esc(c.titulo)}</a></td><td>${esc(c.agenteNome)}</td><td>${esc(c.processoTitulo ?? "—")}</td><td>${dataHora(c.criadaEm)}</td></tr>`).join("")}</table>`}`;
  ligarLinhas(app.querySelector("table") ?? app);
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
  // Conversa nova: exemplos para começar com um clique.
  if (c.mensagens.length === 0) {
    const ideias = /cobran/i.test(c.agenteNome) ? ["Quem está com parcela atrasada?", "Quanto entra este mês?", "Quero lançar uma cobrança nova"]
      : proc ? ["Resuma este processo em poucas linhas", "Quais são os próximos passos?", "Quais documentos ainda faltam?", "Explique o último andamento para eu passar ao cliente"]
      : ["Quais processos estão ativos?", "Procure um cliente pelo nome", "Escreva uma mensagem para um cliente"];
    const caixa = document.createElement("div");
    caixa.className = "ideias";
    caixa.innerHTML = ideias.map((t) => `<button type="button" class="chip">${esc(t)}</button>`).join("");
    caixa.onclick = (e) => { const b = e.target.closest("button"); if (b) { texto.value = b.textContent; texto.focus(); } };
    msgs.appendChild(caixa);
  }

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
    msgs.querySelectorAll(".confirmar, .ideias").forEach((b) => b.remove());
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
    if (!(await confirmarExclusao("esta conversa"))) return;
    await api(`/api/conversas/${id}`, { method: "DELETE" });
    location.hash = "#/conversas";
  };
});
