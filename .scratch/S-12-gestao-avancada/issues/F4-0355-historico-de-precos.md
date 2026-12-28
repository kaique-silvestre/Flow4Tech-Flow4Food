# F4-0355: Histórico de preços do produto

**What to build:** Todo caminho que muda preço (produto, promoção, preço da unidade, planilha e desfazer da planilha) grava quem, quando, de quanto para quanto e por qual caminho, numa tabela só de acréscimo. O cadastro do produto mostra "Histórico de preços", do mais novo para o mais antigo. Começa vazio, sem reconstruir o passado. Histórias 22.

**Blocked by:** None (can start immediately)

**Touches:** backend/src/Cardapio/**, backend/src/Api/**, frontend/packages/api-client, backend/migrations, frontend/app/src/features/cardapio/**

**Nature:** mixed

**tdd-scope:** required

**Migrações reservadas:** 0820..0829

**Status:** done

- [x] Cada caminho que muda preço grava uma linha com a origem; salvar sem mudar o preço não grava
- [x] Tabela só de acréscimo, com RLS, na mesma unidade de trabalho da mudança
- [x] Permitido, negado e outra organização na leitura
- [x] ADR-040 aberto com a parte do histórico

**Nota:** a importação do cardápio não tem "desfazer" no sistema, então esse caminho não existe para gravar (ADR-040).
