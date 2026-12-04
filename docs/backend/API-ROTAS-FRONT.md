# API do Help Desk — rotas usadas pelo front

Base: `{VITE_API_BASE_URL}/api/v1`. Toda rota exige `Authorization: Bearer <JWT do Bubble>` (exceto os links assinados de anexo).
Erros vêm como `ProblemDetails` com `correlation_id`: 422 regra de negócio, 404 não encontrado, 403 sem permissão, 409 conflito.

## Rotas

| # | Método e rota | Quem | Para que serve | Tela |
|---|---|---|---|---|
| 1 | `GET /me` | todos | Identidade do token (nome, e-mail, unidade, `isSupportAgent`) | ambas |
| 2 | `GET /faqs?status&search&cursor&pageSize` | todos | Lista paginada de FAQs, já com `upvotedByMe`, `image` e `resolutionImage`. `search` casa título, descrição, código do FAQ e código do chamado | FAQ |
| 3 | `GET /faqs/{faqId}` | todos | Um FAQ | FAQ |
| 4 | `POST /faqs` | todos | Registra a dúvida: **cria o FAQ e abre o chamado vinculado** (idempotente por `idempotencyKey`) | FAQ |
| 5 | `POST /faqs/{faqId}/upvote` | todos | Alterna "também tenho essa dúvida"; devolve `{askCount, upvoted}` | FAQ |
| 6 | `POST /tickets/{ticketId}/attachments` | dono do chamado / agente | Pede URL assinada de upload da imagem | FAQ |
| 7 | `PUT {uploadUrl}` | quem recebeu a URL | Envia o binário (a assinatura é a autorização, sem Bearer) | FAQ |
| 8 | `GET /support/tickets?status&cursor&pageSize` | agente | Fila do Help Desk: chamado + FAQ + mensagens (com notas internas) + imagem | Help Desk |
| 9 | `GET /support/tickets/{ticketId}` | agente | Um chamado no mesmo formato | Help Desk |
| 10 | `POST /tickets/{ticketId}/messages` | agente | Resposta pública ou nota interna (`visibility`: `Public`/`Internal`) | Help Desk |
| 11 | `POST /tickets/{ticketId}/transitions` | agente | Muda o status (`targetStatus`: `Em Atendimento`, `Aguardando Solicitante`, `Resolvido`) | Help Desk |
| 12 | `POST /support/tickets/{ticketId}/resolution` | agente | "Resolver e sincronizar": move o chamado, grava a resolução oficial no FAQ (com imagem opcional) e registra no histórico | Help Desk |
| 13 | `PUT /me/profile` | todos | Corrige nome e celular no cadastro do Bubble; grava também nos chamados e FAQs já abertos; devolve token novo `{ token, expiresInSeconds }` | FAQ e Help Desk |

Já existiam e continuam: `POST/GET /tickets`, `GET /tickets/{id}`, `PATCH /tickets/{id}/meta`, `POST /tickets/{id}/resolve`, `GET /health`.
O front **não** abre chamado direto: chamado nasce do FAQ (rota 4).

### Corpos principais

- `POST /faqs`: `{ title, problemDescription, problemField, specificScreen, bugType, bugSubType, scope: Alto|Medio|Baixo, impact: Alto|Medio|Baixo, frequency: Alta|Media|Baixa, urgency: Alta|Media|Baixa, idempotencyKey }`.
  `problemField` e `bugType` são listas fechadas (`Domain/Rules/FaqTaxonomy.cs`). A severidade é calculada no servidor (ADR-012); `POST /tickets` também exige `urgency`.
- `POST /tickets/{id}/transitions`: `{ targetStatus, reason? }`. "Novo" não é destino manual. Reabrir exige `reason` (o front já envia).
- `POST /tickets/{id}/attachments`: só `image/png`, `image/jpeg`, `image/webp` e `image/gif` (422 para o resto). O `PUT` maior que o `sizeBytes` declarado volta 413.
- `POST /support/tickets/{id}/resolution`: `{ resolutionSummary, faqStatus: Resolvido|Solução de Contorno|Em Análise|Pendente, idempotencyKey, resolutionAttachmentId? }`. A imagem é um anexo do próprio chamado (`POST /tickets/{id}/attachments`, já enviado); ela substitui a anterior da resolução e aparece como `resolutionImage` no FAQ. Republicar sem imagem remove a imagem anterior.
- `PUT /me/profile`: `{ name, phone }`. Nome de 3 a 120 caracteres; celular com DDD (10 ou 11 dígitos, com ou sem 55). Grava no cadastro da pessoa no Bubble (`cadastro de parceiros e usuários`: `Nome`, `telefone`), nunca no User da empresa, e devolve um token novo: o front precisa trocar o token em uso.

### Visibilidade da severidade

`severity`, `severityScore` e `severityBreakdown` (rotas de FAQ) e `severity`, `severityScore`, `impact`, `scope`, `frequency` e `urgency` (rotas de `/tickets`) só vêm preenchidos para `support_agent`; para os demais chegam `null`.

## Token (D-04)

JWT HS256 **assinado pela API**; a chave (`BubbleSecurity:SigningKey`) fica só no servidor. Claims: `sub`, `tenant_id`, `roles` (`support_agent` para suporte), `name`, `email`, `phone`, `iss=bubble-comprove`, `aud=helpdesk-api`, `exp`, `iat`, `jti`.
`unit` ainda não é preenchida pela troca de sessão.

### `POST /api/v1/auth/session` (sem Bearer)

Corpo `{ "sessionId": "<unique id do HelpDeskSessao>" }`; resposta `{ "token": "...", "expiresInSeconds": 10800 }`.

1. A API lê o registro pela Data API do Bubble e identifica o usuário pelo `Created By`, que só o servidor do Bubble preenche.
2. Apaga o registro (uso único) e recusa os criados há mais de 60 s.
3. Recusa criador sem e-mail (visitante anônimo).
4. `support_agent` só para quem tem a permissão `Administrador` **e** o `_id` do cadastro em `BUBBLE_SUPPORT_AGENT_IDS`. Sem a variável, ninguém recebe o papel.

`401`: sessão inválida, usada, vencida ou anônima. `404`: troca desligada (`BubbleSession:DataApiUrl` ou `BubbleSession:ApiToken` vazios).

## Contrato da página do Bubble com o front

O front roda num iframe da mesma origem do Bubble e conversa por `postMessage`:
`helpdesk:ready` e `helpdesk:token-request` pedem um token, que o host devolve em `helpdesk:session`; `helpdesk:logout` encerra o login no Bubble.

A ponte pronta está no repositório do front, em `bubble/session-host.html`. A montagem no Bubble está em [`../DEPLOY-PRODUCAO.md`](../DEPLOY-PRODUCAO.md).

O JWT vale 3 horas (`TokenTtlSeconds=10800`). O front guarda o token em `sessionStorage`, compartilhado entre FAQ e Help Desk na mesma aba. Ao expirar ou receber `401`, apaga o token, encerra a sessão Bubble e redireciona para `index`; não renova silenciosamente.

## Configuração necessária no servidor

- `Cors:AllowedOrigins`: já contém `https://comprover.bubbleapps.io` e `http://localhost:3000`. Acrescente o domínio próprio, se houver.
- `Storage:PublicBaseUrl`: URL **pública HTTPS** da API. As URLs de upload/download são montadas com ela; vazia, qualquer rota que precise assinar link (upload da imagem, ou listar FAQ/chamado que tenha imagem) responde 500 com essa mensagem. Em desenvolvimento já vale `http://localhost:5112/`.
- A API precisa estar em HTTPS público: a página do Bubble bloqueia chamada HTTP (conteúdo misto). O Mongo continua atrás do túnel/rede interna, só a API é exposta.

## Build do front

```powershell
cd front_end\SUPORTE-HELP-DESK-
$env:VITE_API_BASE_URL = "https://SUA-API-PUBLICA"
node scripts\build-bubble.mjs
```

O script recusa URL vazia ou `http://` que não seja localhost, e imprime a URL gravada. Em dev local, digite o token na tela (gerado por `scripts\New-DevToken.ps1 -Role agent`); sem `VITE_API_BASE_URL`, a API é o host da página, porta 5112.

## Regras que o servidor aplica (o front só exibe o erro)

- Fluxo de status: `Recebido → EmTriagem → AguardandoAtendimento` é do Worker; o agente move a partir de `Em Atendimento`.
  Mexer num chamado ainda em triagem devolve 422 ("Transição inválida").
- Status do FAQ acompanha o do chamado: Novo=Pendente, Em Atendimento/Aguardando Solicitante=Em Análise, Resolvido=Resolvido.
  "Solução de Contorno" só existe via `resolution`.
- Chamado Resolvido reaberto exige motivo; chamado Fechado não aceita alterações.
- SLA (`slaDeadline`) aparece depois da classificação pelo Worker; até lá o front mostra "SLA em cálculo".

## Ainda não existe (decisão pendente)

- Reações (emoji) do FAQ: ficam só no navegador de quem usa, sem rota.
- Tempo real: a tela atualiza a cada 20 s. O hub SignalR (`/hubs/tickets`) já existe no backend e pode substituir o polling.
- Foto de perfil: preferência local por usuário; o servidor não guarda foto.
- Sincronização do FAQ com o Comprove (D-12, `FaqSyncEnabled=false`).
