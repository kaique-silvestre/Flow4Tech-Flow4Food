-- F4-0279: administradores delegados. Duas colunas de autoria nos administradores (quem criou e quem desativou) e a marca de senha redigitada recente na SESSAO (a janela que deixa
-- mudar administradores; vale para uma sessao so e e conferida no servidor). Nada de tabela nova: o escopo por organizacao do administrador vem com o F4-0277.
-- Os privilegios por tabela do papel da plataforma (0350) ja cobrem as colunas novas.
ALTER TABLE plataforma_administradores
  ADD COLUMN criado_por uuid REFERENCES plataforma_administradores (id),
  ADD COLUMN desativado_por uuid REFERENCES plataforma_administradores (id);

ALTER TABLE plataforma_sessoes
  ADD COLUMN reautenticada_em timestamptz;
