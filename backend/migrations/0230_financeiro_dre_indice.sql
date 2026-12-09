-- DRE gerencial (F4-0230): a despesa paga entra no periodo pelo dia do pagamento (regime de caixa), entao a consulta do DRE varre contas_pagar_pagamentos por data.
CREATE INDEX contas_pagar_pagamentos_por_dia ON contas_pagar_pagamentos (organizacao_id, pago_em);
