// Cobrança: quanto cada cliente deve, em quantas parcelas, de quais processos, e as baixas pelo valor pago de fato.
"use strict";

const reais = (v) => (v ?? 0).toLocaleString("pt-BR", { style: "currency", currency: "BRL" });
/** Aceita "1.500,50", "1500,50", "1500.50" ou "1500". */
function lerValor(texto) {
  let t = String(texto ?? "").replace(/[R$\s]/g, "");
  if (t.includes(",")) t = t.replace(/\./g, "").replace(",", ".");
  const n = Number(t);
  return Number.isFinite(n) ? Math.round(n * 100) / 100 : NaN;
}
const valorCampo = (v) => (v ? v.toLocaleString("pt-BR", { minimumFractionDigits: 2, maximumFractionDigits: 2 }) : "");
const FORMAS_PAGAMENTO = ["Pix", "Dinheiro", "Transferência", "Boleto", "Cartão", "Depósito", "Outra"];
const SITUACAO_COBRANCA = { EmDia: ["Em dia", ""], Atrasada: ["Atrasada", "atrasada"], Quitada: ["Quitada", "ligada"] };
const SITUACAO_PARCELA = { Paga: ["Paga", "ligada"], Parcial: ["Parcial", "nova"], Aberta: ["Em aberto", ""], Atrasada: ["Atrasada", "atrasada"] };
const etiquetaSit = (mapa, s) => `<span class="etiqueta ${mapa[s]?.[1] ?? ""}">${mapa[s]?.[0] ?? s}</span>`;

rota(/^#\/cobranca$/, async () => {
  const clienteId = parametro("cliente");
  const situacao = parametro("situacao") ?? "abertas";
  app.innerHTML = `
    <div class="titulo-tela"><div><h1>Cobrança</h1><p>Quanto cada cliente deve e o que já entrou.</p></div><button id="nova">+ Nova cobrança</button></div>
    <div id="totais" class="indicadores"></div>
    <div class="barra">
      <input id="busca" type="search" placeholder="Filtrar por cliente ou descrição" size="34">
      <div class="chips" id="situacao">${[["abertas", "Em aberto"], ["atrasadas", "Atrasadas"], ["quitadas", "Quitadas"], ["todas", "Todas"]]
        .map(([v, t]) => `<button type="button" class="chip${v === situacao ? " ativo" : ""}" data-sit="${v}">${t}</button>`).join("")}</div>
      ${clienteId ? `<a class="pequeno" href="#/cobranca">Ver de todos os clientes</a>` : ""}
    </div>
    <div id="lista"></div>`;
  pilulaDeslizante(document.getElementById("situacao"));

  const carregar = async () => {
    const termo = document.getElementById("busca").value;
    const sit = document.querySelector("#situacao .ativo")?.dataset.sit ?? "abertas";
    const r = await api(`/api/cobrancas?situacao=${sit}&busca=${encodeURIComponent(termo)}${clienteId ? "&clienteId=" + clienteId : ""}`);
    const t = r.totais;
    document.getElementById("totais").innerHTML = `
      <div class="indicador"><div class="numero">${reais(t.aReceber)}</div><div class="rotulo">A receber${clienteId ? " deste cliente" : ""}</div></div>
      <a class="indicador" href="#/cobranca?situacao=atrasadas${clienteId ? "&cliente=" + clienteId : ""}"><div class="numero" style="${t.atrasado ? "color:var(--perigo)" : ""}">${reais(t.atrasado)}</div>
        <div class="rotulo">Em atraso${t.atrasadas ? ` · ${t.atrasadas} cobrança${t.atrasadas === 1 ? "" : "s"}` : ""}</div></a>
      <div class="indicador"><div class="numero">${reais(t.recebidoNoMes)}</div><div class="rotulo">Recebido este mês</div></div>`;
    document.getElementById("lista").innerHTML = r.itens.length === 0
      ? telaVazia("cobranca", termo || sit !== "todas" ? "Nenhuma cobrança aqui" : "Nenhuma cobrança ainda", termo || sit !== "todas" ? "Troque o filtro acima para ver as outras." : "Lance quanto o cliente deve e em quantas vezes; as baixas se ajustam sozinhas.")
      : `<table><tr><th>Cliente</th><th>Do que é</th><th>Total</th><th>Parcelas</th><th>Pago</th><th>Falta</th><th>Próximo vencimento</th><th>Situação</th><th></th></tr>
        ${r.itens.map((c) => `<tr class="link" data-id="${c.id}">
          <td><span class="com-bola">${avatar(c.clienteNome)}<strong>${esc(c.clienteNome)}</strong></span></td>
          <td>${esc(c.descricao)}${c.processos.length ? `<div class="suave pequeno">${c.processos.map(esc).join(" · ")}</div>` : ""}</td>
          <td>${reais(c.valorTotal)}</td>
          <td>${c.parcelasPagas}/${c.parcelas} <span class="suave pequeno">de ${reais(c.valorParcela)}</span></td>
          <td>${reais(c.pago)}${c.valorTotal > 0 ? `<div class="progresso fino${c.pago >= c.valorTotal ? " cheio" : ""}" title="${Math.min(100, Math.round((c.pago / c.valorTotal) * 100))}% pago"><div style="width:${Math.min(100, (c.pago / c.valorTotal) * 100)}%"></div></div>` : ""}</td>
          <td>${c.saldo < 0 ? `<span class="suave">pagou ${reais(-c.saldo)} a mais</span>` : reais(c.saldo)}</td>
          <td>${c.proximoVencimento ? `${data(c.proximoVencimento)} <span class="suave pequeno">${reais(c.proximoValor)}</span>` : ""}</td>
          <td>${etiquetaSit(SITUACAO_COBRANCA, c.situacao)}${c.parcelasAtrasadas ? ` <span class="suave pequeno">${reais(c.valorAtrasado)}</span>` : ""}</td>
          <td>${c.situacao !== "Quitada" ? `<button class="sec mini" data-baixa="${c.id}">Dar baixa</button>` : ""}</td></tr>`).join("")}</table>`;
  };

  document.getElementById("lista").onclick = (e) => {
    const baixa = e.target.closest("[data-baixa]");
    if (baixa) return darBaixa(+baixa.dataset.baixa, carregar);
    const linha = e.target.closest("tr[data-id]");
    if (linha && !String(getSelection())) location.hash = `#/cobranca/${linha.dataset.id}`;
  };
  let t;
  document.getElementById("busca").oninput = () => { clearTimeout(t); t = setTimeout(carregar, 250); };
  document.getElementById("situacao").onclick = (e) => {
    const chip = e.target.closest("[data-sit]");
    if (!chip) return;
    document.querySelectorAll("#situacao .chip").forEach((b) => b.classList.toggle("ativo", b === chip));
    carregar();
  };
  document.getElementById("nova").onclick = () => editarCobranca(null, (c) => (location.hash = `#/cobranca/${c.id}`), { clienteId: clienteId ? +clienteId : null });
  await carregar();
});

rota(/^#\/cobranca\/(\d+)$/, (id) => telaCobranca(+id));

async function telaCobranca(id) {
  const c = await api(`/api/cobrancas/${id}`);
  const r = c.resumo;
  const recarregar = () => telaCobranca(id);
  app.innerHTML = `
    <div class="barra">
      <div><h1 style="margin:0">${esc(r.descricao)}</h1>
        <div class="suave"><a href="#/clientes/${r.clienteId}">${esc(r.clienteNome)}</a> · ${etiquetaSit(SITUACAO_COBRANCA, r.situacao)}</div></div>
      <span class="espaco"></span>
      <button class="perigo" id="excluir">Excluir</button>
      <button class="sec" id="editar">Editar</button>
      ${r.situacao === "Atrasada" ? `<button class="sec" id="lembrar">Lembrar o cliente</button>` : ""}
      ${r.situacao !== "Quitada" ? `<button id="baixa">Dar baixa</button>` : ""}
    </div>

    <div class="indicadores" style="margin-top:16px">
      <div class="indicador"><div class="numero">${reais(r.valorTotal)}</div><div class="rotulo">Total · ${r.parcelas}x de ${reais(r.valorParcela)}</div></div>
      <div class="indicador"><div class="numero">${reais(r.pago)}</div><div class="rotulo">Pago · ${r.parcelasPagas} de ${r.parcelas} parcela${r.parcelas === 1 ? "" : "s"}</div>
        <div class="progresso${r.pago >= r.valorTotal ? " cheio" : ""}" style="margin:8px 0 0"><div style="width:${Math.min(100, (r.pago / r.valorTotal) * 100)}%"></div></div></div>
      <div class="indicador"><div class="numero" style="${r.valorAtrasado ? "color:var(--perigo)" : ""}">${reais(Math.max(0, r.saldo))}</div>
        <div class="rotulo">${r.saldo < 0 ? `Pagou ${reais(-r.saldo)} a mais` : "Falta pagar"}${r.valorAtrasado ? ` · ${reais(r.valorAtrasado)} em atraso` : ""}</div></div>
    </div>

    <div class="duas">
      <div class="cartao">
        <h2>Parcelas</h2>
        <p class="suave pequeno">O que ele paga vai quitando as parcelas em ordem: se mandar a mais, o excedente abate a próxima; se mandar a menos, a parcela fica parcial.</p>
        <table><tr><th>Nº</th><th>Vencimento</th><th>Valor</th><th>Pago</th><th>Falta</th><th>Situação</th></tr>
          ${c.listaParcelas.map((p) => `<tr><td>${p.numero}</td><td>${p.vencimento ? data(p.vencimento) : `<span class="suave">sem data</span>`}</td>
            <td>${reais(p.valor)}</td><td>${p.pago ? reais(p.pago) : ""}</td><td>${p.falta ? reais(p.falta) : ""}</td>
            <td>${etiquetaSit(SITUACAO_PARCELA, p.situacao)}</td></tr>`).join("")}</table>
      </div>
      <div>
        <div class="cartao">
          <h2>Pagamentos recebidos</h2>
          ${c.pagamentos.length ? `<ul class="lista-simples">${c.pagamentos.map((p) => `
            <li><span class="hora">${data(p.data)}</span>
              <div style="flex:1"><strong>${reais(p.valor)}</strong>${p.forma ? ` <span class="suave pequeno">· ${esc(p.forma)}</span>` : ""}
                ${p.observacao || p.usuarioNome ? `<div class="suave pequeno">${[p.observacao, p.usuarioNome && "lançado por " + p.usuarioNome].filter(Boolean).map(esc).join(" · ")}</div>` : ""}</div>
              <button class="perigo mini" data-excluir-pag="${p.id}" title="Apagar este lançamento">Excluir</button></li>`).join("")}</ul>`
            : `<div class="vazio">Nenhum pagamento lançado ainda.</div>`}
        </div>
        <div class="cartao">
          <h2>Processos</h2>
          ${c.processos.length ? `<ul class="lista-simples">${c.processos.map((p) => `
            <li><a href="#/processos/${p.id}">${esc(p.titulo)}</a>${p.numero ? ` <span class="suave pequeno">${esc(p.numero)}</span>` : ""}</li>`).join("")}</ul>`
            : `<div class="vazio">Nenhum processo ligado.</div>`}
          ${c.observacoes ? `<h2 style="margin-top:18px">Observações</h2><p style="white-space:pre-wrap">${esc(c.observacoes)}</p>` : ""}
        </div>
      </div>
    </div>`;

  document.getElementById("editar").onclick = () => editarCobranca(id, recarregar);
  // Só abre a conversa com o texto pronto: quem confere e envia é a pessoa, no WhatsApp.
  document.getElementById("lembrar")?.addEventListener("click", async () => {
    const cli = await api(`/api/clientes/${r.clienteId}`), fone = cli.whatsApp || cli.telefone;
    const vencidas = c.listaParcelas.filter((p) => p.situacao === "Atrasada" || (p.situacao === "Parcial" && p.vencimento && p.vencimento < hojeIso()));
    const texto = `Olá, ${cli.nome.split(" ")[0]}! Tudo bem? Passando para lembrar de ${vencidas.length > 1 ? "parcelas" : "uma parcela"} de "${r.descricao}" em aberto: `
      + vencidas.map((p) => `${reais(p.falta)} (venceu em ${data(p.vencimento)})`).join(", ") + ". Se já pagou, pode desconsiderar e nos mandar o comprovante. Qualquer dúvida, estamos à disposição.";
    const d = abrirDialogo(`<h2>Lembrar ${esc(cli.nome)}</h2><textarea class="mensagem-pronta" rows="6" style="width:100%">${esc(texto)}</textarea>
      <div class="barra" style="margin:0">${fone ? `<a class="botao whats" target="_blank">Abrir no WhatsApp</a>` : `<span class="suave pequeno">Este cliente não tem WhatsApp cadastrado.</span>`}
        <button class="sec" id="copiar">Copiar</button><span class="espaco"></span><button class="sec" data-fechar>Fechar</button></div>`);
    const txt = d.querySelector("textarea"), link = d.querySelector(".whats");
    const ligar = () => { if (link) link.href = `https://wa.me/${waNum(fone)}?text=${encodeURIComponent(txt.value)}`; };
    txt.oninput = ligar; ligar();
    d.querySelector("#copiar").onclick = async () => { await navigator.clipboard.writeText(txt.value); aviso("Mensagem copiada."); };
  });
  document.getElementById("baixa")?.addEventListener("click", () => darBaixa(id, recarregar, c));
  document.getElementById("excluir").onclick = async () => {
    if (!(await confirmarExclusao("esta cobrança", `${r.descricao}, de ${r.clienteNome}${c.pagamentos.length ? `, com ${plural(c.pagamentos.length, "pagamento lançado", "pagamentos lançados")}` : ""}. Não dá para desfazer.`))) return;
    try { await api(`/api/cobrancas/${id}`, { method: "DELETE" }); aviso("Cobrança excluída."); location.hash = "#/cobranca"; }
    catch (e) { aviso(e.message, true); }
  };
  app.querySelectorAll("[data-excluir-pag]").forEach((b) => (b.onclick = async () => {
    if (!(await confirmarExclusao("este pagamento", "O valor volta a ficar em aberto."))) return;
    try { await api(`/api/cobrancas/${id}/pagamentos/${b.dataset.excluirPag}`, { method: "DELETE" }); aviso("Pagamento apagado."); recarregar(); }
    catch (e) { aviso(e.message, true); }
  }));
}

/** Diálogo de baixa: sugere o que falta da próxima parcela, mas aceita qualquer valor. */
async function darBaixa(id, depois, cobranca) {
  const c = cobranca ?? await api(`/api/cobrancas/${id}`);
  const r = c.resumo;
  const proxima = c.listaParcelas.find((p) => p.situacao !== "Paga");
  const d = abrirDialogo(`
    <h2>Dar baixa</h2>
    <p class="suave" style="margin-top:-6px">${esc(r.clienteNome)} · ${esc(r.descricao)}<br>
      Falta ${reais(Math.max(0, r.saldo))}${proxima ? ` · parcela ${proxima.numero}/${r.parcelas}${proxima.vencimento ? ` (vence ${data(proxima.vencimento)})` : ""}: ${reais(proxima.falta)}` : ""}</p>
    <form class="form">
      <label>Quanto ele pagou<input name="valor" required inputmode="decimal" value="${valorCampo(proxima?.falta)}" autofocus></label>
      <label>Data<input name="data" type="date" required value="${hojeIso()}"></label>
      <label class="largo">Forma${escolha("forma", FORMAS_PAGAMENTO.map((f) => [f, f]), "Pix")}</label>
      <label class="largo">Observação<input name="observacao" placeholder="Opcional. Ex.: mandou a menos, disse que completa semana que vem"></label>
      <p class="largo suave pequeno" style="margin:0">Lance o valor que entrou de verdade, mesmo que seja diferente da parcela: a diferença passa para a próxima.</p>
      <div class="acoes"><button>Dar baixa</button><button type="button" class="sec" data-fechar>Cancelar</button></div>
    </form>`);
  aoEnviar(d.querySelector("form"), async (corpo) => {
    const valor = lerValor(corpo.valor);
    if (!(valor > 0)) throw new Error("Informe o valor pago. Ex.: 350,00");
    await api(`/api/cobrancas/${id}/pagamentos`, { method: "POST", body: { ...corpo, valor } });
    d.close(); aviso(`Baixa de ${reais(valor)} lançada.`); depois?.();
  });
}

async function editarCobranca(id, depois, padrao = {}) {
  const c = id ? await api(`/api/cobrancas/${id}`) : null;
  const atual = c ? { clienteId: c.resumo.clienteId, descricao: c.resumo.descricao, valorTotal: c.resumo.valorTotal, parcelas: c.resumo.parcelas,
    primeiroVencimento: c.primeiroVencimento, observacoes: c.observacoes, processoIds: c.processos.map((p) => p.id) }
    : { parcelas: 1, processoIds: [], ...padrao };
  const d = abrirDialogo(`
    <h2>${id ? "Editar cobrança" : "Nova cobrança"}</h2>
    <form class="form">
      <label class="largo">Cliente${await campoCliente(atual.clienteId, c?.resumo.clienteNome, true)}</label>
      <label class="largo">Do que é<input name="descricao" required value="${esc(atual.descricao)}" placeholder="Ex.: Honorários da ação de aposentadoria"></label>
      <label>Valor total<input name="valorTotal" required inputmode="decimal" value="${valorCampo(atual.valorTotal)}" placeholder="Ex.: 3.000,00"></label>
      <label>Em quantas vezes<input name="parcelas" type="number" min="1" max="360" required data-num value="${atual.parcelas}"></label>
      <label>1º vencimento<input name="primeiroVencimento" type="date" value="${esc(atual.primeiroVencimento)}"></label>
      <div class="largo ao-vivo" id="previa-caixa" hidden><strong id="previa-valor"></strong><span class="suave pequeno" id="previa"></span></div>
      <div class="largo"><div class="pequeno suave" style="margin-bottom:4px">Processos</div><div id="processos" class="pequeno"></div></div>
      <label class="largo">Observações<textarea name="observacoes" rows="2">${esc(atual.observacoes)}</textarea></label>
      <div class="acoes"><button>Salvar</button><button type="button" class="sec" data-fechar>Cancelar</button></div>
    </form>`);
  const form = d.querySelector("form");
  const previa = () => {
    const total = lerValor(form.valorTotal.value), n = Math.max(1, +form.parcelas.value || 1);
    const venc = form.primeiroVencimento.value;
    const caixa = d.querySelector("#previa-caixa"), valor = d.querySelector("#previa-valor");
    caixa.hidden = !(total > 0);
    if (!(total > 0)) return;
    const novo = `${n}x de ${reais(Math.floor((total / n) * 100) / 100)}`;
    if (valor.textContent !== novo) { valor.textContent = novo; pulsar(valor); }
    d.querySelector("#previa").textContent = venc ? `a 1ª em ${data(venc)} e as outras no mesmo dia dos meses seguintes` : "por mês";
  };
  const carregarProcessos = async (marcados) => {
    const caixa = d.querySelector("#processos");
    const cli = form.clienteId.value;
    if (!cli) { caixa.innerHTML = `<span class="suave">Escolha o cliente para ver os processos dele.</span>`; return; }
    const p = await api(`/api/processos?clienteId=${cli}&tamanho=100`);
    caixa.innerHTML = p.itens.length ? p.itens.map((x) => `
      <label style="flex-direction:row;align-items:center;gap:6px;color:inherit"><input type="checkbox" value="${x.id}" ${marcados.includes(x.id) ? "checked" : ""}>
        ${esc(x.titulo)}${x.numero ? ` <span class="suave">${esc(x.numero)}</span>` : ""}</label>`).join("")
      : `<span class="suave">Esse cliente não tem processo cadastrado.</span>`;
  };
  form.valorTotal.oninput = form.parcelas.oninput = form.primeiroVencimento.oninput = previa;
  form.clienteId.onchange = () => carregarProcessos([]);
  previa(); await carregarProcessos(atual.processoIds);

  aoEnviar(form, async (corpo) => {
    const valorTotal = lerValor(corpo.valorTotal);
    if (!(valorTotal > 0)) throw new Error("Informe o valor total. Ex.: 3.000,00");
    const processoIds = [...d.querySelectorAll("#processos input:checked")].map((i) => +i.value);
    const salvo = await api(id ? `/api/cobrancas/${id}` : "/api/cobrancas", { method: id ? "PUT" : "POST", body: { ...corpo, valorTotal, processoIds } });
    d.close(); aviso("Cobrança salva."); depois?.({ id: salvo.resumo.id });
  });
}
