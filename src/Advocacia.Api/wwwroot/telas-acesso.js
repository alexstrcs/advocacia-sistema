// Login, primeiro acesso, troca de senha, usuários e o indicador de uso da IA.
"use strict";

// =====================================================================
// Telas de acesso (sem menu)
// =====================================================================

function telaAcesso(titulo, conteudo) {
  document.body.classList.add("sem-sessao");
  document.getElementById("dialogo").open && document.getElementById("dialogo").close();
  app.innerHTML = `
    <canvas class="fundo-vivo" aria-hidden="true"></canvas>
    <div class="acesso">
      <img src="img/logo.svg" alt="" class="acesso-logo">
      <div class="cartao">
        <h1>${esc(titulo)}</h1>
        ${conteudo}
      </div>
      <p class="suave pequeno">${esc(nomeEscritorio)}</p>
    </div>`;
  app.querySelector("input")?.focus();
  redeViva(app.querySelector(".fundo-vivo"), { cor: "19,35,63", densidade: 14000 });
}

/** Campo de senha com o olho para mostrar/esconder o que foi digitado. */
const campoSenha = (nome, rotulo, auto, extra = "") => `
  <label>${rotulo}<span class="campo-senha"><input name="${nome}" type="password" required autocomplete="${auto}" ${extra}>
    <button type="button" class="olho" aria-label="Mostrar a senha" title="Mostrar a senha"><svg viewBox="0 0 24 24" aria-hidden="true"><path d="M2 12s3.5-7 10-7 10 7 10 7-3.5 7-10 7S2 12 2 12z"/><circle cx="12" cy="12" r="3"/></svg></button></span></label>`;

function ligarOlhos(raiz) {
  raiz.querySelectorAll(".campo-senha .olho").forEach((b) => (b.onclick = () => {
    const campo = b.previousElementSibling, mostrar = campo.type === "password";
    campo.type = mostrar ? "text" : "password";
    b.classList.toggle("aberto", mostrar);
    b.setAttribute("aria-label", mostrar ? "Esconder a senha" : "Mostrar a senha");
    campo.focus();
  }));
}

const LEMBRAR_LOGIN = "pcp.login"; // só o usuário/e-mail; a senha quem guarda é o navegador, se a pessoa quiser

function telaLogin() {
  sessao = null;
  const salvo = localStorage.getItem(LEMBRAR_LOGIN) ?? "";
  telaAcesso("Entrar", `
    <form class="form-acesso" id="form" method="post" action="#">
      <label>Usuário ou e-mail<input name="login" required autocomplete="username" autocapitalize="none" spellcheck="false" value="${esc(salvo)}"></label>
      ${campoSenha("senha", "Senha", "current-password")}
      <label class="marcar"><input type="checkbox" name="lembrar" ${salvo ? "checked" : ""}> Manter conectado neste computador</label>
      <button>Entrar</button>
      <p class="suave pequeno">Esqueceu a senha? Peça a um administrador do escritório para definir uma senha provisória.</p>
    </form>`);
  const form = document.getElementById("form");
  ligarOlhos(form);
  if (salvo) form.senha.focus();
  aoEnviar(form, async (corpo) => {
    corpo.lembrar = form.lembrar.checked;
    let u;
    try { u = await api("/api/auth/entrar", { method: "POST", body: corpo }); }
    catch (e) { tremer(form.closest(".cartao")); form.senha.select(); throw e; }
    if (corpo.lembrar) localStorage.setItem(LEMBRAR_LOGIN, corpo.login.trim()); else localStorage.removeItem(LEMBRAR_LOGIN);
    // Pede ao navegador/app para oferecer "salvar senha" (Chrome e Edge). Onde não houver suporte, nada acontece.
    try { if (window.PasswordCredential) await navigator.credentials.store(new PasswordCredential({ id: corpo.login.trim(), password: corpo.senha, name: u.nome })); } catch { }
    u.trocarSenha ? telaSenhaObrigatoria(u) : entrarNoSistema(u);
  });
}

function telaPrimeiroAcesso() {
  telaAcesso("Primeiro acesso", `
    <p class="suave">Crie o usuário administrador do escritório. Depois, em <strong>Usuários</strong>, ele cadastra o resto da equipe.</p>
    <form class="form-acesso" id="form">
      <label>Seu nome<input name="nome" required autocomplete="name"></label>
      <label>E-mail<input name="email" type="email" required autocomplete="email"></label>
      <label>Nome de usuário <span class="pequeno">(opcional, para entrar sem digitar o e-mail)</span><input name="nomeUsuario" autocomplete="username" autocapitalize="none" spellcheck="false" placeholder="ex.: joao.silva"></label>
      ${campoSenha("senha", "Senha", "new-password", 'minlength="8"')}
      <label>Repita a senha<input name="confirmacao" type="password" required autocomplete="new-password"></label>
      <p class="suave pequeno">Mínimo de 8 caracteres, com letras e números.</p>
      <button>Criar e entrar</button>
    </form>`);
  aoEnviar(document.getElementById("form"), async (corpo) => {
    if (corpo.senha !== corpo.confirmacao) throw new Error("As senhas não conferem.");
    if (corpo.nomeUsuario) localStorage.setItem(LEMBRAR_LOGIN, corpo.nomeUsuario.trim());
    entrarNoSistema(await api("/api/auth/primeiro-acesso", { method: "POST", body: corpo }));
  });
}

const camposNovaSenha = () => `
  <label>Senha atual<input name="senhaAtual" type="password" required autocomplete="current-password"></label>
  ${campoSenha("novaSenha", "Nova senha", "new-password", 'minlength="8"')}
  <label>Repita a nova senha<input name="confirmacao" type="password" required autocomplete="new-password"></label>
  <p class="suave pequeno">Mínimo de 8 caracteres, com letras e números.</p>`;

async function enviarNovaSenha(corpo) {
  if (corpo.novaSenha !== corpo.confirmacao) throw new Error("As senhas não conferem.");
  return api("/api/auth/trocar-senha", { method: "POST", body: { senhaAtual: corpo.senhaAtual, novaSenha: corpo.novaSenha } });
}

function telaSenhaObrigatoria(usuario) {
  telaAcesso("Crie a sua senha", `
    <p class="suave">Olá, ${esc(usuario.nome.split(" ")[0])}! Você entrou com uma senha provisória. Escolha uma senha só sua para continuar.</p>
    <form class="form-acesso" id="form">${camposNovaSenha()}<button>Salvar e entrar</button></form>`);
  ligarOlhos(app);
  aoEnviar(document.getElementById("form"), async (corpo) => entrarNoSistema(await enviarNovaSenha(corpo)));
}

function dialogoTrocarSenha() {
  const d = abrirDialogo(`
    <form class="form-acesso" id="form-senha">
      <h2>Trocar senha</h2>
      ${camposNovaSenha()}
      <div class="barra" style="margin:0"><button>Salvar</button><button type="button" class="sec" data-fechar>Cancelar</button></div>
    </form>`);
  ligarOlhos(d);
  aoEnviar(d.querySelector("form"), async (corpo) => {
    sessao = await enviarNovaSenha(corpo);
    d.close(); aviso("Senha alterada. As outras sessões abertas foram encerradas.");
  });
}

// =====================================================================
// Indicador de uso da IA (rodapé do menu)
// =====================================================================

let _usoIa = null;

async function atualizarIndicadorIa() {
  const el = document.getElementById("indicador-ia");
  try {
    const [status, uso] = await Promise.all([api("/api/status"), api("/api/ia/uso")]);
    _usoIa = uso;
    if (!status.claudeConfigurado) {
      el.className = "indicador-ia desligado";
      el.innerHTML = `<span class="rotulo">IA sem chave</span>`;
    } else if (!uso.limitado) {
      el.className = "indicador-ia";
      el.innerHTML = `<span class="rotulo">IA ativa</span>`;
    } else {
      el.className = "indicador-ia nivel-" + uso.nivel;
      el.innerHTML = `<span class="rotulo">IA</span><span class="trilho"><span style="width:${uso.percentual}%"></span></span><span class="pct">${uso.percentual}%</span>`;
    }
    el.title = uso.limitado ? `Uso da IA neste mês: ${uso.percentual}% do plano` : "";
    el.onclick = dialogoUsoIa;
  } catch { /* indicador é secundário: sem ele o sistema segue normal */ }
}

function dialogoUsoIa() {
  const u = _usoIa;
  if (!u) return;
  const renova = new Date(u.renovaEm + "T00:00").toLocaleDateString("pt-BR");
  const texto = !u.limitado ? `<p>O plano deste escritório não tem limite de uso da IA.</p>` : `
    <div class="uso-grande nivel-${u.nivel}"><span class="trilho"><span style="width:${u.percentual}%"></span></span><strong>${u.percentual}%</strong></div>
    <p>do plano <strong>${esc(u.plano)}</strong> usado neste mês. A franquia renova em <strong>${renova}</strong>.</p>
    ${u.pacotesNoMes ? `<p class="suave pequeno">Inclui ${u.pacotesNoMes} pacote(s) adicional(is) contratado(s) neste mês.</p>` : ""}
    ${u.nivel === "esgotado" ? `<p class="alerta">A franquia deste mês acabou. Os agentes voltam a responder com um pacote adicional ou na renovação.</p>` : ""}
    ${u.nivel === "aviso" ? `<p class="suave pequeno">Perto do limite. Conversas longas e documentos grandes são o que mais consome.</p>` : ""}
    ${ehAdmin() ? `<button id="contratar">Contratar pacote adicional · ${esc(u.precoPacote)}</button>`
      : u.nivel === "esgotado" ? `<p class="suave pequeno">Peça a um administrador para contratar um pacote adicional.</p>` : ""}`;
  const d = abrirDialogo(`<h2>Uso da IA</h2>${texto}
    <div class="barra" style="margin:12px 0 0"><span class="espaco"></span><button class="sec" data-fechar>Fechar</button></div>`);
  const b = d.querySelector("#contratar");
  if (b) b.onclick = async () => {
    if (!(await confirmar(`Contratar mais um pacote de IA por ${u.precoPacote}?`, "Vale para este mês. O valor entra na próxima fatura do escritório.", { botao: "Contratar" }))) return;
    try {
      await api("/api/ia/pacotes", { method: "POST", body: { confirmo: true } });
      d.close(); aviso("Pacote adicional contratado."); atualizarIndicadorIa();
    } catch (err) { aviso(err.message, true); }
  };
}

// =====================================================================
// Usuários (só administrador)
// =====================================================================

/** Senha provisória legível: o administrador repassa para a pessoa, que troca no primeiro acesso. */
function gerarSenhaProvisoria() {
  const letras = "abcdefghjkmnpqrstuvwxyz", numeros = "23456789";
  const v = new Uint32Array(10);
  crypto.getRandomValues(v);
  return [...v].map((n, i) => (i % 3 === 2 ? numeros[n % numeros.length] : letras[n % letras.length])).join("");
}

rota(/^#\/usuarios$/, async () => {
  const [usuarios, membros] = await Promise.all([api("/api/usuarios"), api("/api/equipe?incluirInativos=true")]);
  const perfis = Object.entries(PERFIS);
  app.innerHTML = `
    <h1>Usuários</h1>
    <div class="duas">
      <div class="cartao">
        <table>
          <tr><th>Nome</th><th>Perfil</th><th>Último acesso</th><th></th></tr>
          ${usuarios.map((u) => `<tr>
            <td>${esc(u.nome)} ${u.ativo ? "" : '<span class="etiqueta">inativo</span>'}${u.trocarSenha ? ' <span class="etiqueta">senha provisória</span>' : ""}
              <br><span class="suave pequeno">${u.nomeUsuario ? `<strong>${esc(u.nomeUsuario)}</strong> · ` : ""}${esc(u.email)}</span></td>
            <td>${esc(PERFIS[u.perfil])}${u.acessoFinanceiro ? ' <span class="etiqueta">financeiro</span>' : ""}</td>
            <td class="pequeno">${u.ultimoAcesso ? dataHora(u.ultimoAcesso) : "—"}</td>
            <td style="white-space:nowrap"><button class="sec mini" data-editar="${u.id}">Editar</button>
              <button class="sec mini" data-senha="${u.id}">Nova senha</button></td></tr>`).join("")}
        </table>
        <p class="suave pequeno"><strong>Administrador:</strong> tudo, inclusive usuários, agentes e integrações.
          <strong>Advogado:</strong> o dia a dia e as configurações de equipe e mensagens.
          <strong>Secretaria:</strong> o dia a dia, sem excluir registros.
          <strong>Financeiro:</strong> vê e lança a cobrança (o administrador sempre tem).</p>
      </div>
      <div class="cartao">
        <h2>Novo usuário</h2>
        <form class="form-acesso" id="novo">
          <label>Nome<input name="nome" required></label>
          <label>E-mail<input name="email" type="email" required></label>
          <label>Nome de usuário <span class="pequeno">(opcional)</span><input name="nomeUsuario" autocapitalize="none" spellcheck="false" placeholder="ex.: joao.silva"></label>
          <label>Perfil<select name="perfil">${opcoes(perfis, "Advogado")}</select></label>
          <label>Na equipe como<select name="membroId" data-num>${opcoes(membros.map((m) => [m.id, m.nome]), "", "— criar com o mesmo nome —")}</select></label>
          <label><span><input type="checkbox" name="acessoFinanceiro"> Acesso financeiro (cobrança e valores)</span></label>
          <label>Senha provisória<span class="barra" style="margin:0"><input name="senhaProvisoria" required style="flex:1" value="${gerarSenhaProvisoria()}"><button type="button" class="sec mini" id="gerar">Gerar outra</button></span></label>
          <p class="suave pequeno">Passe a senha provisória para a pessoa; no primeiro acesso ela cria a própria senha.</p>
          <button>Cadastrar</button>
        </form>
      </div>
    </div>`;

  const form = document.getElementById("novo");
  document.getElementById("gerar").onclick = () => (form.senhaProvisoria.value = gerarSenhaProvisoria());
  aoEnviar(form, async (corpo) => {
    corpo.acessoFinanceiro = form.acessoFinanceiro.checked;
    await api("/api/usuarios", { method: "POST", body: corpo });
    await equipe(true);
    await rotear();
    mostrarSenha(corpo.nome, corpo.senhaProvisoria);
  });

  app.querySelectorAll("[data-editar]").forEach((b) => (b.onclick = () => {
    const u = usuarios.find((x) => x.id === +b.dataset.editar);
    const d = abrirDialogo(`
      <form class="form-acesso">
        <h2>${esc(u.nome)}</h2>
        <p class="suave pequeno">${esc(u.email)}</p>
        <label>Nome<input name="nome" required value="${esc(u.nome)}"></label>
        <label>Nome de usuário <span class="pequeno">(para entrar sem o e-mail; vazio = só e-mail)</span><input name="nomeUsuario" autocapitalize="none" spellcheck="false" value="${esc(u.nomeUsuario ?? "")}" placeholder="ex.: joao.silva"></label>
        <label>Perfil<select name="perfil">${opcoes(perfis, u.perfil)}</select></label>
        <label>Na equipe como<select name="membroId" data-num>${opcoes(membros.map((m) => [m.id, m.nome]), u.membroId, "— nenhum —")}</select></label>
        <label><span><input type="checkbox" name="ativo" ${u.ativo ? "checked" : ""}> Pode entrar no sistema</span></label>
        <label><span><input type="checkbox" name="acessoFinanceiro" ${u.acessoFinanceiro ? "checked" : ""}> Acesso financeiro (cobrança e valores)</span></label>
        <p class="suave pequeno">O administrador sempre tem acesso financeiro. Mudar o perfil ou o acesso encerra as sessões abertas da pessoa.</p>
        <div class="barra" style="margin:0"><button>Salvar</button><button type="button" class="sec" data-fechar>Cancelar</button></div>
      </form>`);
    const f = d.querySelector("form");
    aoEnviar(f, async (corpo) => {
      corpo.ativo = f.ativo.checked;
      corpo.acessoFinanceiro = f.acessoFinanceiro.checked;
      corpo.nomeUsuario = f.nomeUsuario.value.trim(); // vazio tira o nome de usuário
      if (corpo.membroId == null) corpo.membroId = u.membroId; // "nenhum" mantém o vínculo atual
      await api(`/api/usuarios/${u.id}`, { method: "PUT", body: corpo });
      d.close(); aviso("Usuário salvo."); rotear();
    });
  }));

  app.querySelectorAll("[data-senha]").forEach((b) => (b.onclick = async () => {
    const u = usuarios.find((x) => x.id === +b.dataset.senha);
    const senha = gerarSenhaProvisoria();
    if (!(await confirmar(`Definir uma senha provisória para ${u.nome}?`, "A senha atual deixa de valer e as sessões abertas são encerradas.", { botao: "Definir senha" }))) return;
    try {
      await api(`/api/usuarios/${u.id}/redefinir-senha`, { method: "POST", body: { senhaProvisoria: senha } });
      await rotear();
      mostrarSenha(u.nome, senha);
    } catch (err) { aviso(err.message, true); }
  }));
});

/** A senha provisória fica na tela até a pessoa fechar: num aviso ela sumia antes de dar tempo de anotar. */
function mostrarSenha(nome, senha) {
  const d = abrirDialogo(`<h2>Senha provisória</h2>
    <p>Passe para ${esc(nome)}: <code class="senha">${esc(senha)}</code></p>
    <p class="suave pequeno">No próximo acesso o sistema pede para criar uma senha nova. Depois de fechar, ela não aparece mais.</p>
    <div class="barra" style="margin:0"><button class="sec" id="copiar-senha">Copiar</button><span class="espaco"></span><button data-fechar>Já anotei</button></div>`);
  d.querySelector("#copiar-senha").onclick = async () => { await navigator.clipboard.writeText(senha); aviso("Senha copiada."); };
}
