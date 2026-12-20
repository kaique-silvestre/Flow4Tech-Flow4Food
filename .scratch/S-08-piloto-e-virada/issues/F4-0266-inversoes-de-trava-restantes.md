# F4-0266: Inversões de trava que restam entre auditoria e regra de negócio

**What to build:** Cinco caminhos antigos ainda podem dar deadlock (40P01) ou segurar a casa, achados na revisão do F4-0265 por leitura do código (não reproduzidos). Cada um passa a seguir a ordem do ADR-003: travas de negócio em ordem estável, depois auditoria, depois o registro no commit. Histórias 33 e 34.

1. Reconstrução dos relatórios contra o consumidor de comissões: `Equipe/Infrastructure/ComissoesInfrastructure.cs:271` audita antes de o consumidor de relatórios pedir a trava compartilhada; a reconstrução segura a exclusiva e audita no fim. É o mais grave: o consumidor segura a trava da auditoria enquanto espera.
2. Importação de estoque: `Compras/Application/GestaoDaImportacaoDeEstoque.cs` cria insumo e fornecedor (auditados) antes de travar os saldos.
3. Cancelar comanda paga: `Pagamentos/Application/GestaoDePagamentos.cs` trava os turnos na ordem dos pagamentos.
4. Estorno de compra: `Financeiro/Application/ContasDeCompras.cs` audita uma conta antes de travar a próxima.
5. Troca de unidade: `Organizacao/Application/UnidadesDoUsuario.cs` audita antes de atualizar a sessão.

**Blocked by:** F4-0265. Bloqueia o piloto.

**Touches:** backend/src/{Equipe,Relatorios,Compras,Pagamentos,Caixa,Financeiro,Organizacao,Identidade}/**, backend/src/Api/Program.cs, backend/tests/**, docs/adr/003-*, docs/agents/dados-e-tenant.md

**Nature:** objective

**tdd-scope:** required (seam: rota HTTP autenticada ou consumidor contra PostgreSQL real, com intercalação controlada)

**Status:** done

- [x] Cada caminho tem teste com intercalação controlada que falha antes e passa depois, ou explicação de por que não é alcançável
- [x] Reconstruir relatórios com vendas em andamento não trava os lançamentos por espera da auditoria
- [x] Os cinco caminhos saem da lista de exceções do ADR-003 (a revisão achou outros, na importação de estoque: F4-0268)
