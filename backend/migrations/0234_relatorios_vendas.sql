-- Relatorios de vendas (F4-0228): vendas por garcom, por produto e pico por horario leem a base de leitura de 0227/0229. So duas coisas novas, ambas derivadas dos eventos e refeitas pela
-- reconstrucao:
--   relatorio_comandas.hora_local  hora cheia (0-23) do relogio da unidade quando a comanda FECHOU (`comanda.fechada`); nula para comanda fechada antes desta migracao ate a reconstrucao.
--                                  O dia da semana do pico vem do dia operacional (`dia`), nao da hora, para a madrugada contar no dia da casa.
--   relatorio_itens_vendidos_por_comanda (indice)  as consultas por garcom/metodo/categoria ligam o item a comanda.
ALTER TABLE relatorio_comandas ADD COLUMN hora_local smallint CHECK (hora_local BETWEEN 0 AND 23);

CREATE INDEX relatorio_itens_vendidos_por_comanda ON relatorio_itens_vendidos (organizacao_id, comanda_id);
