/** The five factory profiles as the screen names them (prototype `PROFILES`). The key is what the server stores; nothing here decides a permission. */
const nomesDosPerfis: Readonly<Record<string, string>> = {
  super: "Super admin",
  suporte: "Suporte",
  financeiro: "Financeiro",
  operacoes: "Operações",
  leitura: "Somente leitura",
};

export const descricoesDosPerfis: Readonly<Record<string, string>> = {
  super: "Tudo, sem restrição. Conta protegida.",
  suporte: "Vê organizações e entra como usuário, conforme a política da pessoa.",
  financeiro: "Assinaturas, planos e cobrança.",
  operacoes: "Funcionalidades, comunicados, saúde da plataforma.",
  leitura: "Consulta tudo que é de leitura.",
};

export const nomeDoPerfil = (chave: string): string => nomesDosPerfis[chave] ?? chave;

/** "Novo administrador" never offers the super admin: the only one comes from the operation console. */
export const perfisOferecidos = (chaves: readonly string[]): string[] => chaves.filter((c) => c !== "super");

/** The keys in factory order, for the moment before the matrix arrives. */
export const perfisDeFabrica: readonly string[] = Object.keys(nomesDosPerfis);
