/** The shape of the ledger while it loads: indicators, the balance card, the toolbar and the table rows, full width like what replaces it. */
export function EsqueletoDasComissoes({ label }: { label: string }) {
  return (
    <div role="status" aria-label={label} aria-busy="true" className="eq-esq">
      <div className="f4-statgrid" aria-hidden="true">
        {[0, 1, 2].map((i) => (
          <span key={i} className="f4-skeleton eq-esq-cartao" />
        ))}
      </div>
      <span className="f4-skeleton eq-esq-saldo" aria-hidden="true" />
      <div className="eq-esq-barra" aria-hidden="true">
        <span className="f4-skeleton eq-esq-busca" />
        <span className="f4-skeleton eq-esq-chips" />
      </div>
      <div className="eq-esq-tabela" aria-hidden="true">
        {[0, 1, 2, 3, 4].map((i) => (
          <span key={i} className="f4-skeleton eq-esq-linha" />
        ))}
      </div>
    </div>
  );
}

/** The strip of tabs and the ledger, while the permissions that decide the tabs are still unknown. */
export function EsqueletoDaEquipe() {
  return (
    <div className="eq-esq-tela">
      <div className="eq-esq-abas" aria-hidden="true">
        <span className="f4-skeleton" />
        <span className="f4-skeleton" />
        <span className="f4-skeleton" />
      </div>
      <EsqueletoDasComissoes label="Carregando a equipe" />
    </div>
  );
}
