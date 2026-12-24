-- Central de avisos (F4-0305). Um aviso por pessoa: `natureza` acao (pede algo que a pessoa pode fazer, some quando o fato se resolve) ou aviso (so informa).
-- `chave` e a chave de deduplicacao: o mesmo fato (ex.: conta X venceu hoje) grava no maximo uma vez por pessoa, entao dispara uma vez por transicao.
-- Nunca guarda segredo; o texto pode trazer valor porque so chega a quem pode agir. O e-mail NAO le este texto (corpo generico).
CREATE TABLE avisos (
  id             uuid PRIMARY KEY,
  organizacao_id uuid        NOT NULL REFERENCES organizacoes (id),
  usuario_id     uuid        NOT NULL,
  unidade_id     uuid,
  tipo           text        NOT NULL CHECK (length(tipo) BETWEEN 3 AND 80),
  area           text        NOT NULL CHECK (length(area) BETWEEN 3 AND 40),
  gravidade      text        NOT NULL CHECK (gravidade IN ('info', 'atencao', 'critico')),
  natureza       text        NOT NULL CHECK (natureza IN ('acao', 'aviso')),
  chave          text        NOT NULL CHECK (length(chave) BETWEEN 3 AND 200),
  titulo         text        NOT NULL CHECK (length(titulo) BETWEEN 1 AND 160),
  texto          text        NOT NULL CHECK (length(texto) <= 500),
  link           text        CHECK (length(link) <= 300),
  criado_em      timestamptz NOT NULL,
  lida_em        timestamptz,
  resolvida_em   timestamptz,
  UNIQUE (organizacao_id, id),
  UNIQUE (organizacao_id, usuario_id, chave),
  FOREIGN KEY (organizacao_id, usuario_id) REFERENCES contas (organizacao_id, id)
);

CREATE INDEX avisos_da_pessoa ON avisos (organizacao_id, usuario_id, criado_em DESC, id);

-- Ajuste por perfil: o perfil recebe (true) ou nao recebe (false) o tipo. Sem linha vale o padrao (quem pode agir recebe a Acao). Tipo obrigatorio nao tem linha (a aplicacao recusa).
CREATE TABLE aviso_destinatarios (
  organizacao_id uuid        NOT NULL REFERENCES organizacoes (id),
  tipo           text        NOT NULL CHECK (length(tipo) BETWEEN 3 AND 80),
  perfil_id      uuid        NOT NULL,
  recebe         boolean     NOT NULL,
  atualizado_por uuid        NOT NULL,
  atualizado_em  timestamptz NOT NULL,
  PRIMARY KEY (organizacao_id, tipo, perfil_id),
  FOREIGN KEY (organizacao_id, perfil_id) REFERENCES perfis (organizacao_id, id) ON DELETE CASCADE
);

ALTER TABLE avisos ENABLE ROW LEVEL SECURITY;
ALTER TABLE avisos FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON avisos
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

ALTER TABLE aviso_destinatarios ENABLE ROW LEVEL SECURITY;
ALTER TABLE aviso_destinatarios FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON aviso_destinatarios
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

REVOKE TRUNCATE, REFERENCES, TRIGGER ON avisos, aviso_destinatarios FROM flow4tech_app;
REVOKE DELETE ON avisos FROM flow4tech_app;
REVOKE ALL ON avisos, aviso_destinatarios FROM PUBLIC;
