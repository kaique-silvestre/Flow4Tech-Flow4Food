-- Dashboard (F4-0231): quais widgets cada perfil personalizado ve. Uma linha por (organizacao, perfil); sem linha = o padrao (todos os widgets que a pessoa pode ver).
-- `widgets` guarda as chaves separadas por virgula, na ordem do catalogo (texto vazio = nenhum). Nao ha chave estrangeira para a tabela de perfis: o modulo so conhece o id.
-- A configuracao e do dono, entao so a rota `dashboard:configurar` escreve; o app tem INSERT/UPDATE/DELETE porque restaurar o padrao apaga a linha.
CREATE TABLE dashboard_widgets_perfil (
  organizacao_id uuid        NOT NULL REFERENCES organizacoes (id),
  perfil_id      uuid        NOT NULL,
  widgets        text        NOT NULL,
  atualizado_por uuid        NOT NULL,
  atualizado_em  timestamptz NOT NULL,
  PRIMARY KEY (organizacao_id, perfil_id)
);

ALTER TABLE dashboard_widgets_perfil ENABLE ROW LEVEL SECURITY;
ALTER TABLE dashboard_widgets_perfil FORCE  ROW LEVEL SECURITY;
CREATE POLICY isolamento ON dashboard_widgets_perfil
  USING (organizacao_id = (SELECT app_organizacao_id()))
  WITH CHECK (organizacao_id = (SELECT app_organizacao_id()));

REVOKE TRUNCATE, REFERENCES, TRIGGER ON dashboard_widgets_perfil FROM flow4tech_app;
REVOKE ALL ON dashboard_widgets_perfil FROM PUBLIC;
