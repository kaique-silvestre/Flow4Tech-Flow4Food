-- F4-0317: prazo quente de retencao por plano. O prazo global (todas as categorias) mora no documento de parametros da plataforma (grupo "retencao", versionado, 0370); o plano pode
-- sobrescrever so o prazo quente (meses). Sem linha = o plano usa o global. Tabela da plataforma: sem organizacao_id, sem RLS, sem privilegio para a aplicacao; o papel da plataforma tem
-- SELECT/INSERT/UPDATE, nunca DELETE (voltar ao global = quente_meses NULL).
CREATE TABLE plataforma_planos_retencao (
  plano_id      uuid        PRIMARY KEY REFERENCES plataforma_planos (id),
  quente_meses  integer     CHECK (quente_meses BETWEEN 1 AND 120),
  atualizado_em timestamptz NOT NULL
);
REVOKE ALL ON plataforma_planos_retencao FROM PUBLIC;
REVOKE ALL ON plataforma_planos_retencao FROM flow4tech_app;
GRANT SELECT, INSERT, UPDATE ON plataforma_planos_retencao TO flow4tech_plataforma;
