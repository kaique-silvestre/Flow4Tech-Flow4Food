-- Excluir um perfil citado por um convite (F4-0264): um convite pendente impede a exclusao (a aplicacao responde 409); um convite aceito, revogado ou vencido nao impede e so perde a
-- ligacao com o perfil. So a coluna perfil_id fica nula: organizacao_id continua, entao a linha nunca sai da organizacao.
ALTER TABLE convites DROP CONSTRAINT convites_organizacao_id_perfil_id_fkey;
ALTER TABLE convites ADD CONSTRAINT convites_organizacao_id_perfil_id_fkey
  FOREIGN KEY (organizacao_id, perfil_id) REFERENCES perfis (organizacao_id, id) ON DELETE SET NULL (perfil_id);
