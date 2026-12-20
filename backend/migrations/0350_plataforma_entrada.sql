-- F4-0275: Control Tower, entrada. Identidade propria dos administradores da plataforma (D14): tabelas SEM organizacao_id e SEM RLS, que a credencial da aplicacao
-- web NAO le nem grava. Quem as usa e o papel da plataforma (flow4tech_plataforma, abaixo); o console de operacao herda esse papel so para criar o primeiro super admin.
--
-- 1) Papel proprio, no padrao do flow4tech_operador: sem login aqui (o migrador da LOGIN e a senha por PLATFORM_DB_PASSWORD), sem superusuario, sem BYPASSRLS, sem DDL.
--    Nao herda a aplicacao: nao enxerga nenhuma tabela de organizacao.
DO $$
BEGIN
  IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'flow4tech_plataforma') THEN
    CREATE ROLE flow4tech_plataforma NOLOGIN NOSUPERUSER NOBYPASSRLS NOCREATEDB NOCREATEROLE;
  END IF;
END
$$;
GRANT flow4tech_plataforma TO flow4tech_operador;

-- 2) Administradores. Um so super admin (indice parcial), protegido por gatilho: nao muda de perfil, nao desativa, nao some (ninguem tem DELETE).
CREATE TABLE plataforma_administradores (
  id                  uuid PRIMARY KEY,
  nome                text        NOT NULL CHECK (length(nome) BETWEEN 1 AND 120),
  email               text        NOT NULL UNIQUE CHECK (email = lower(email) AND length(email) BETWEEN 3 AND 254),
  perfil              text        NOT NULL CHECK (perfil IN ('super', 'suporte', 'financeiro', 'operacoes', 'leitura')),
  super_admin         boolean     NOT NULL DEFAULT false,
  ativo               boolean     NOT NULL DEFAULT true,
  senha_hash          text        NOT NULL,
  deve_trocar_senha   boolean     NOT NULL,
  temporaria_expira_em timestamptz,
  versao_credencial   integer     NOT NULL DEFAULT 1,
  criado_em           timestamptz NOT NULL,
  desativado_em       timestamptz,
  CONSTRAINT plataforma_admin_super_coerente CHECK (super_admin = (perfil = 'super'))
);
CREATE UNIQUE INDEX plataforma_administradores_um_super ON plataforma_administradores (super_admin) WHERE super_admin;

CREATE FUNCTION plataforma_proteger_super()
RETURNS trigger
LANGUAGE plpgsql
AS $$
BEGIN
  IF OLD.super_admin AND (NEW.super_admin IS DISTINCT FROM OLD.super_admin OR NEW.perfil IS DISTINCT FROM OLD.perfil OR NOT NEW.ativo) THEN
    RAISE EXCEPTION 'o super admin da plataforma e protegido' USING ERRCODE = '42501';
  END IF;
  RETURN NEW;
END
$$;
CREATE TRIGGER plataforma_administradores_proteger_super
  BEFORE UPDATE ON plataforma_administradores
  FOR EACH ROW EXECUTE FUNCTION plataforma_proteger_super();

-- 3) Sessoes de administrador (ADR-010): linha no banco, token de acesso curto so a nomeia; um refresh por sessao, trocado a cada uso (o anterior fica para detectar reuso).
CREATE TABLE plataforma_sessoes (
  id                    uuid PRIMARY KEY,
  administrador_id      uuid        NOT NULL REFERENCES plataforma_administradores (id),
  versao_credencial     integer     NOT NULL,
  deve_trocar_senha     boolean     NOT NULL,
  refresh_hash          bytea       NOT NULL,
  refresh_anterior_hash bytea,
  criada_em             timestamptz NOT NULL,
  ultima_atividade_em   timestamptz NOT NULL,
  expira_inatividade_em timestamptz NOT NULL,
  expira_em             timestamptz NOT NULL,
  revogada_em           timestamptz,
  revogada_motivo       text,
  ip                    text,
  agente                text
);
CREATE INDEX plataforma_sessoes_refresh ON plataforma_sessoes (refresh_hash);
CREATE INDEX plataforma_sessoes_refresh_anterior ON plataforma_sessoes (refresh_anterior_hash) WHERE refresh_anterior_hash IS NOT NULL;
CREATE INDEX plataforma_sessoes_administrador ON plataforma_sessoes (administrador_id) WHERE revogada_em IS NULL;

-- 4) Trilha de auditoria da plataforma: append-only por PRIVILEGIO (so SELECT e INSERT), encadeada por hash (sequencia 1, 2, 3... e hash do anterior). Os textos de antes/depois sao
--    guardados exatamente como entraram no hash (texto, nao jsonb, que reordena chaves).
CREATE TABLE plataforma_auditoria (
  id               uuid PRIMARY KEY,
  sequencia        bigint      NOT NULL UNIQUE CHECK (sequencia >= 1),
  administrador_id uuid,
  acao             text        NOT NULL CHECK (length(acao) BETWEEN 3 AND 120),
  resultado        text        NOT NULL CHECK (resultado IN ('sucesso', 'negado', 'falha')),
  objeto_tipo      text,
  objeto_id        text,
  antes            text,
  depois           text,
  ip               text,
  correlacao       text,
  em               timestamptz NOT NULL,
  hash_anterior    text        NOT NULL,
  hash             text        NOT NULL
);

-- 5) Privilegios. As tabelas nascem com os privilegios padrao da aplicacao: tira tudo dela e do publico, e da so o que o papel da plataforma precisa.
REVOKE ALL ON plataforma_administradores, plataforma_sessoes, plataforma_auditoria FROM PUBLIC;
REVOKE ALL ON plataforma_administradores, plataforma_sessoes, plataforma_auditoria FROM flow4tech_app;
GRANT SELECT, INSERT, UPDATE ON plataforma_administradores, plataforma_sessoes TO flow4tech_plataforma;
GRANT SELECT, INSERT ON plataforma_auditoria TO flow4tech_plataforma;
