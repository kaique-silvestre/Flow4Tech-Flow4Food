-- Pacote do contador mensal (F4-0316). O pedido do pacote e o seu estado; o ZIP em si fica na camada fria (cifrado, chave por organizacao), nunca no banco.
--   pacotes_contador  um pedido por (organizacao, id): mes (primeiro dia), unidades escolhidas (jsonb ordenado), quem pediu (so ele baixa), estado (pendente -> pronto | falhou; pronto -> expirado),
--                     e, pronto, a chave fria, o tamanho, o SHA-256 do ZIP e a validade (expira_em). Nada aqui e fonte de verdade: o pacote se refaz dos relatorios do mes.
-- Dado de organizacao: RLS exata, FK composta. Sem DELETE para o papel da aplicacao: o registro do pedido e a prova de quem pediu e quando.
CREATE TABLE pacotes_contador (
  organizacao_id uuid        NOT NULL REFERENCES organizacoes (id),
  id             uuid        NOT NULL,
  unidade_id     uuid        NOT NULL,
  usuario_id     uuid        NOT NULL,
  sessao_id      uuid        NOT NULL,
  mes            date        NOT NULL CHECK (mes = date_trunc('month', mes)::date),
  unidades       jsonb       NOT NULL CHECK (jsonb_typeof(unidades) = 'array' AND jsonb_array_length(unidades) >= 1),
  estado         text        NOT NULL CHECK (estado IN ('pendente', 'pronto', 'falhou', 'expirado')),
  chave_fria     text,
  tamanho_bytes  bigint      CHECK (tamanho_bytes IS NULL OR tamanho_bytes > 0),
  sha256         text        CHECK (sha256 IS NULL OR length(sha256) = 64),
  arquivos       integer     CHECK (arquivos IS NULL OR arquivos > 0),
  criado_em      timestamptz NOT NULL,
  pronto_em      timestamptz,
  expira_em      timestamptz,
  PRIMARY KEY (organizacao_id, id),
  FOREIGN KEY (organizacao_id, unidade_id) REFERENCES unidades (organizacao_id, id),
  FOREIGN KEY (organizacao_id, usuario_id) REFERENCES contas (organizacao_id, id),
  CHECK ((estado IN ('pronto', 'expirado')) = (chave_fria IS NOT NULL AND pronto_em IS NOT NULL AND expira_em IS NOT NULL))
);
CREATE INDEX pacotes_contador_do_usuario ON pacotes_contador (organizacao_id, usuario_id, criado_em DESC);
CREATE INDEX pacotes_contador_pendentes ON pacotes_contador (organizacao_id, unidade_id, estado);

ALTER TABLE pacotes_contador ENABLE ROW LEVEL SECURITY;
ALTER TABLE pacotes_contador FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON pacotes_contador
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

REVOKE DELETE, TRUNCATE, REFERENCES, TRIGGER ON pacotes_contador FROM flow4tech_app;
REVOKE ALL ON pacotes_contador FROM PUBLIC;
