-- Relatorios and Financeiro (F4-0304): what the complete DRE needs beyond F4-0230.
--   contas_pagar.competencia           the accrual date of a bill (null: the due date counts); the DRE by accrual groups on COALESCE(competencia, vence_em).
--   relatorio_comandas.desconto_centavos / taxa_servico_centavos   what the comanda gave away and charged as service, frozen when it closes (the event already carries them);
--                                      comandas closed before this migration read zero until a rebuild of the read model rewrites them.
ALTER TABLE contas_pagar ADD COLUMN competencia date;
ALTER TABLE relatorio_comandas ADD COLUMN desconto_centavos bigint NOT NULL DEFAULT 0 CHECK (desconto_centavos >= 0);
ALTER TABLE relatorio_comandas ADD COLUMN taxa_servico_centavos bigint NOT NULL DEFAULT 0 CHECK (taxa_servico_centavos >= 0);
