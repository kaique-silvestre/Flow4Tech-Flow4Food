-- F4-0288: impersonacao com politica por administrador (S13, D15, historias 51 a 59).
--
-- 1) impersonacoes (tabela da ORGANIZACAO, RLS exata): um pedido aceito pela plataforma. A plataforma entrega ao administrador um CODIGO de uso unico e curto (`i1.<org>.<segredo>`, so o SHA-256
--    fica aqui, como convites e recuperacoes: a organizacao do codigo e um localizador, a busca roda sob a RLS dela); o app troca o codigo por uma sessao em `POST /impersonacao/entrar`. A linha guarda
--    quem (administrador_id e nome, copiados: a organizacao precisa ver o nome mesmo que a plataforma mude), como quem (conta_id), modo, motivo, quando entrou, quando acaba e como acabou.
--    O administrador NAO tem chave estrangeira: vive em outra tabela e outro papel (a trilha da organizacao nao pode depender da plataforma).
CREATE TABLE impersonacoes (
  id                uuid PRIMARY KEY,
  organizacao_id    uuid NOT NULL REFERENCES organizacoes (id),
  administrador_id  uuid NOT NULL,
  administrador_nome text NOT NULL CHECK (length(btrim(administrador_nome)) BETWEEN 1 AND 200),
  conta_id          uuid NOT NULL,
  modo              text NOT NULL CHECK (modo IN ('leitura', 'escrita')),
  motivo            text CHECK (motivo IS NULL OR length(btrim(motivo)) BETWEEN 1 AND 500),
  minutos           integer CHECK (minutos IS NULL OR minutos BETWEEN 1 AND 1440),
  codigo_hash       bytea NOT NULL CHECK (length(codigo_hash) = 32),
  criada_em         timestamptz NOT NULL,
  codigo_expira_em  timestamptz NOT NULL,
  entrada_em        timestamptz,
  fim_em            timestamptz,
  encerrada_em      timestamptz,
  encerrada_por     text CHECK (encerrada_por IN ('administrador', 'tempo', 'chave-global', 'revogada', 'codigo-vencido')),
  UNIQUE (organizacao_id, id),
  UNIQUE (organizacao_id, codigo_hash),
  CHECK (codigo_expira_em > criada_em),
  CHECK ((entrada_em IS NULL) = (fim_em IS NULL)),
  CHECK ((encerrada_em IS NULL) = (encerrada_por IS NULL)),
  FOREIGN KEY (organizacao_id, conta_id) REFERENCES contas (organizacao_id, id)
);

CREATE INDEX impersonacoes_abertas ON impersonacoes (organizacao_id) WHERE encerrada_em IS NULL;

ALTER TABLE impersonacoes ENABLE ROW LEVEL SECURITY;
ALTER TABLE impersonacoes FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON impersonacoes
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));
-- Historico: a aplicacao le, grava e atualiza (fecha); nunca apaga.
REVOKE DELETE, TRUNCATE, REFERENCES, TRIGGER ON impersonacoes FROM flow4tech_app;
REVOKE ALL ON impersonacoes FROM PUBLIC;

-- 2) A sessao do app aponta para o pedido que a abriu: e a marca "isto e um administrador, nao a pessoa". A chave composta impede apontar para pedido de OUTRA organizacao.
ALTER TABLE sessoes ADD COLUMN impersonacao_id uuid;
ALTER TABLE sessoes ADD CONSTRAINT sessoes_impersonacao_fk FOREIGN KEY (organizacao_id, impersonacao_id) REFERENCES impersonacoes (organizacao_id, id);
CREATE INDEX sessoes_impersonadas ON sessoes (organizacao_id) WHERE impersonacao_id IS NOT NULL AND revogada_em IS NULL;

-- 3) Auditoria da organizacao: o administrador real como ATOR (usuario_id segue sendo a pessoa imitada, o contexto). Entra no hash so quando existe, para os registros antigos continuarem verificando.
ALTER TABLE auditoria_registros ADD COLUMN administrador_id uuid;

-- 4) Politica por administrador (plataforma; sem organizacao_id e sem RLS como as outras plataforma_*). Sem linha = padrao do perfil (so leitura, 30 min, motivo obrigatorio). As organizacoes permitidas sao o
--    ESCOPO que o administrador ja tem (plataforma_escopo_organizacoes, F4-0277/0279): uma lista so. O super admin nao tem politica (D15: livre).
CREATE TABLE plataforma_politicas_impersonacao (
  administrador_id  uuid PRIMARY KEY REFERENCES plataforma_administradores (id),
  permite_escrita   boolean NOT NULL,
  minutos_maximos   integer NOT NULL CHECK (minutos_maximos BETWEEN 1 AND 1440),
  motivo_obrigatorio boolean NOT NULL,
  atualizada_em     timestamptz NOT NULL,
  atualizada_por    uuid NOT NULL REFERENCES plataforma_administradores (id)
);
REVOKE ALL ON plataforma_politicas_impersonacao FROM PUBLIC;
REVOKE ALL ON plataforma_politicas_impersonacao FROM flow4tech_app;
GRANT SELECT, INSERT, UPDATE ON plataforma_politicas_impersonacao TO flow4tech_plataforma;
