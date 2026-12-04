# Deploy em produção: FAQ e Help Desk da Comprove

Passo a passo para levar backend, banco, front e Bubble para produção. Execute **na ordem**.
Nenhum segredo entra neste repositório.

| Peça | Onde roda em produção |
|---|---|
| API, Worker, RabbitMQ | Servidor `.160`, stack do Portainer (`deploy/docker-compose.yml`) |
| MongoDB (`helpdesk_database`) | Servidor `.142`, alcançado por túnel SSH |
| URL pública da API | `https://api-helpdesk.niojfc.cloud` |
| Telas `faq` e `suporte_helpdesk` | App Bubble `comprover` (versão publicada) |

O login anterior foi validado só localmente em `version-test`, antes da persistência de 3 horas.
**Ainda não validados:** persistência entre páginas e expiração de 3 horas, logout no navegador, usuário comum e visitante no Bubble real, o banco do servidor e o ciclo de chamado deste ambiente.

---

## 0. Travas: não avance com item aberto

- [ ] **Segurança do app Bubble:** a revisão de segurança (contas, permissões e acesso aos dados) foi concluída e aprovada pelo responsável. Este repositório é público: os itens são tratados em canal interno.
- [ ] **Front:** o código-fonte mais recente (o das páginas publicadas no Bubble) está no GitHub, ou foi decidido publicar o HTML atual sem novo build.
- [ ] **Limite de requisições** definido na Cloudflare ou no proxy, em especial para `/api/v1/auth/session`, que não exige Bearer e consulta o Bubble. A API não limita.
- [ ] **SLA:** ADR-008 confirmada (hoje "Proposto").

## 1. Versionar o código

1. Neste repositório, revise o diff, rode os testes (item 1.1), faça commit e envie para a `main` (de preferência por Pull Request).
2. No repositório do front (`SUPORTE-FAQ-HELPDESK-FRONT-`), versione `bubble/session-host.html`. Antes, integre o código mais recente que está em outra máquina.
   - `src/state/bubbleNavigation.ts` e a mudança em `HelpDeskScreen.tsx` (Acesso rápido) **ainda não foram publicados**. Revise junto com o código novo.
   - `bubble/atalhos-suporte.html` (ícones) ainda não foi instalado no Bubble.

### 1.1 Testes

Requer SDK do .NET 10 e um MongoDB **descartável** em replica set. Nunca aponte os testes para o banco de produção.

```bash
ConnectionStrings__HelpDeskMongo="mongodb://127.0.0.1:27017/?replicaSet=rs0" dotnet test backend/Comprove.HelpDesk.sln
```

Referência: 63 unitários e 68 de integração passando. Não use `:` no caminho das pastas (o MSBuild falha).

## 2. Banco no `.142`

1. **Faça backup** do que já existir em `helpdesk_database` e confirme que sabe restaurar.
2. No MONGOSH, como administrador, rode `infra/mongo/criar-helpdesk-database.js` (idempotente; cria coleções, índices, SLA, fila padrão e o usuário `helpdesk_app`). A API cria os índices restantes ao iniciar.
3. Preencha `AGENTES` em `infra/mongo/configurar-filas.js` com o **unique id no Bubble publicado** de cada agente e rode. Cada agente precisa ter a permissão `Administrador`. Não versione a lista, se ela não puder ser pública. Sem agentes, os chamados esperam sem responsável. Rodar com a lista vazia **remove** os agentes cadastrados.
4. Rode `infra/mongo/verificar-helpdesk-database.js` como `helpdesk_app`. Siga apenas com `BANCO PRONTO PARA A API`.
5. Tenant: o login grava `BUBBLE_TENANT_ID` (padrão `comprover`) no token, e a API só mostra dados do mesmo tenant. Confira `db.tickets.distinct("tenant_id")` e `db.faqs.distinct("tenant_id")`. Valores como `tenant-dev` são de teste.

> **Nunca** rode `infra/mongo/limpar-dados-de-teste.js` em um banco com dados reais.

## 3. Servidor `.160`

1. Prepare a chave do túnel SSH: seção 1 de [`../deploy/README.md`](../deploy/README.md).
2. Gere o `.env` **no servidor** com `bash gerar-env.sh`. Ele pede o endereço da API, a senha do `helpdesk_app` e o token da Data API do Bubble, e cria chaves novas. Não reaproveite chaves de desenvolvimento.
3. Se já existe um `.env` ou uma stack, **não gere outro**: acrescente só as variáveis de login (`BUBBLE_DATA_API_URL`, `BUBBLE_DATA_API_TOKEN`, `BUBBLE_TENANT_ID`). Trocar chaves invalida tokens e links assinados. Um `.env` gerado antes do login por sessão não as tem, e a stack falha com `defina BUBBLE_DATA_API_URL`.
4. Redes: a stack usa faixas fixas `10.207.0.0/25` (o `.160` esgotou os pools automáticos do Docker). Confira com `ip route` e `docker network inspect` que nada usa `10.207.0.x`; se usar, defina `HELPDESK_NET_PREFIX` nas variáveis da stack.

| Variável | Valor |
|---|---|
| `PUBLIC_API_URL` | `https://api-helpdesk.niojfc.cloud/` (com barra final) |
| `BUBBLE_SIGNING_KEY` | Assina o JWT. Só no servidor |
| `STORAGE_LINK_SIGNING_KEY` | Assina os links de anexos |
| `MONGO_CONNECTION_STRING` | Usuário `helpdesk_app`, via `mongo-tunnel:27018` |
| `RABBITMQ_USER` / `RABBITMQ_PASSWORD` | Gerados no servidor |
| `BUBBLE_DATA_API_URL` | `https://comprover.bubbleapps.io/api/1.1` (**sem** `version-test`) |
| `BUBBLE_DATA_API_TOKEN` | Token da aba API do Bubble. Acesso amplo: só no servidor. Prefira um token exclusivo desta API |
| `BUBBLE_TENANT_ID` | `comprover` |
| `BUBBLE_SUPPORT_AGENT_IDS` | `_id` do cadastro de quem atende o Help Desk, do Bubble de **produção** (vírgula para mais de um). Vazio: ninguém acessa |
| `OPENWA_ENABLED` | `false` até o passo 7 |

5. Crie ou atualize a stack no Portainer (seção 3 do `deploy/README.md`) e configure o HTTPS (seção 4).

## 4. Conferir a API

| Teste | Esperado |
|---|---|
| `curl -s http://127.0.0.1:5112/health` (no servidor) | `Healthy` (Mongo e RabbitMQ) |
| `curl -i https://api-helpdesk.niojfc.cloud/api/v1/me` | `401` |
| Comando abaixo | `401`. Se vier `404`, faltam variáveis de login; se vier `500`, veja os logs da `api` (URL, token ou tipo no Bubble) |
| `/swagger` | `404` |

```bash
curl -i -X POST https://api-helpdesk.niojfc.cloud/api/v1/auth/session \
  -H 'Content-Type: application/json' -d '{"sessionId":"1700000000000x100000000000000001"}'
```

Um `401` aqui **não prova** que o token da Data API está certo para todas as operações; o teste real é o passo 6.
Confira também nos logs que o Worker subiu sem erro e que `rabbitmq-init` terminou com código 0.

## 5. Bubble

### 5.1 O que precisa existir (já criado no `version-test`)

| Item | Configuração |
|---|---|
| Tipo `HelpDeskSessao` | Sem campos próprios. Data API ativa. Privacidade: `everyone` sem nenhuma permissão; regra `criador` (`This HelpDeskSessao's Creator is Current User`) apenas com visualização, sem busca |
| `faq` e `suporte_helpdesk`: botão de ID `comprove-session-btn` | Workflow "clicked": **Create a new HelpDeskSessao** → **Run javascript** (Toolbox): `window.comproveSessionCreated('<Result of step 1's unique id>')` |
| Mesmas páginas: botão de ID `comprove-logout-btn` | Workflow "clicked": **Log the user out** → **Go to page index** |
| Elemento HTML das duas páginas | Conteúdo inteiro de `dist-bubble/faq.bubble.html` e `dist-bubble/helpdesk.bubble.html` (o build já inclui configuração de produção e ponte de sessão); **"Run as iframe" desligado** |

A ponte mantém o JWT em `sessionStorage` da aba do navegador. Ao navegar entre FAQ e Help Desk na mesma aba, o segundo app reutiliza o JWT válido e não cria outro `HelpDeskSessao`. O token expira após 3 horas; a ponte apaga o cache, aciona o logout Bubble e leva o usuário para `index`. Para testar em `version-test`, a API configurada precisa consultar a Data API do Bubble em modo de teste; a API de produção consulta os dados publicados e não encontra sessões criadas no branch de teste.

Os botões precisam continuar **visíveis para o Bubble** (a ponte os esconde por CSS). Elemento oculto no editor não existe na página.

### 5.2 Publicar

**Atenção:** publicar leva para produção **todas** as alterações pendentes do `version-test`, inclusive de outras pessoas.

1. Revise as alterações pendentes com a equipe e anote a versão publicada atual, para poder voltar.
2. Confira no editor que as duas páginas não têm token fixo nem dados de prévia.
3. Troque `COMPROVE_CONFIG.apiUrl` nas **duas** páginas para `https://api-helpdesk.niojfc.cloud`. A ponte usa esse mesmo valor. A CSP do app já lista o domínio em `connect-src` e `img-src`.
4. Publique.
5. **Depois**, volte o `apiUrl` do `version-test` para o endereço de teste. A API de produção só enxerga sessões do banco publicado, então o login do `version-test` apontado para ela falha.
   - Toda publicação seguinte exige repetir os passos 3 a 5. Uma melhoria futura é escolher a URL pelo caminho (`/version-test` ou publicado).
6. Na versão publicada, confirme a privacidade do `HelpDeskSessao`, a Data API ativa para o tipo e para `User`, e as permissões dos usuários (os dados são separados dos de teste).
7. Revise a CSP publicada e deixe só os domínios que a produção usa.

### 5.3 Quando houver um novo build do front

No repositório do front: `VITE_API_BASE_URL=https://api-helpdesk.niojfc.cloud npm run build:bubble` e cole o arquivo inteiro de cada tela. O build grava `COMPROVE_CONFIG` (token vazio, `carregarLista: true`) e embute `bubble/session-host.html`, então nada se perde ao colar. Mantenha "Run as iframe" desligado.

## 6. Testes de aceite (versão publicada)

| Cenário | Esperado |
|---|---|
| Administrador abre `faq` e `suporte_helpdesk` na mesma aba | O segundo app reaproveita a sessão; sem nova troca por `HelpDeskSessao` |
| Uso após a expiração de 3 horas | Limpa o token, encerra a sessão Bubble e redireciona para `index` para novo login |
| Usuário comum | `faq` abre; Help Desk mostra acesso restrito |
| Visitante sem login | Nenhum dado; sessão recusada |
| "Sair da conta" | Apaga o token da aba, encerra o login do Bubble e vai para `index`. O JWT já emitido continua válido no servidor até vencer (até 3 h) |
| `HelpDeskSessao` sem token pela Data API | Não lista registros nem devolve campos |
| Após os testes | Não há acúmulo de `HelpDeskSessao`. Com a API fora do ar, registros podem sobrar: apague os antigos |
| Ciclo completo, com um chamado de teste combinado | Dúvida com anexo → triagem do Worker → agente atribuído → resposta → "Resolver e sincronizar" → FAQ atualizado |

O chamado de teste fica no banco de produção: combine antes como identificá-lo e tratá-lo.

## 7. WhatsApp (opcional, por último)

Só depois do passo 6: seção 5 do `deploy/README.md`. A partir daí, toda resolução de chamado com celular **envia mensagem real**.

## Voltar atrás

| Peça | Como |
|---|---|
| Backend | Reverter o commit e **Pull and redeploy**. **Não apague os volumes** |
| Banco | Restaurar o backup do passo 2, avaliando os dados criados depois dele |
| Bubble | Voltar para a versão publicada anotada no passo 5.2 |
