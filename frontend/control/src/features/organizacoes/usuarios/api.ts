// Users and profiles of an organization in the Control Tower (F4-0278): the HTTP contract of /control/api/organizacoes/{id}/usuarios and /perfis.
import { chamar } from "../../../api";
import { ErroDeApi, executar } from "../api";

interface Nome {
  id: string;
  nome: string;
}

export interface Usuario {
  id: string;
  nome: string;
  email: string | null;
  usuario: string | null;
  dono: boolean;
  ativo: boolean;
  deveTrocarSenha: boolean;
  credencialExpiraEm: string | null;
  ultimoAcesso: string | null;
  perfis: Nome[];
  unidades: Nome[];
}

export interface Usuarios {
  usuarios: Usuario[];
  unidades: Nome[];
}

interface Perfil {
  id: string;
  nome: string;
  modeloChave: string | null;
  ativo: boolean;
  bloqueado: boolean;
  regras: number;
  titulares: number;
}

interface Modelo {
  chave: string;
  nome: string;
  permissoes: number;
  perfilId: string | null;
}

export interface Perfis {
  perfis: Perfil[];
  modelos: Modelo[];
}

/** Shown once: the server keeps only the hash. */
export interface Credencial {
  id: string | null;
  credencialTemporaria: string;
  expiraEm: string;
}

const base = (organizacao: string) => `/control/api/organizacoes/${encodeURIComponent(organizacao)}`;

async function ler<T>(caminho: string): Promise<T> {
  const resposta = await chamar(caminho);
  if (!resposta.ok) {
    throw new ErroDeApi(resposta.status);
  }

  return (await resposta.json()) as T;
}

export const listarUsuarios = (organizacao: string) => ler<Usuarios>(`${base(organizacao)}/usuarios`);

export const listarPerfis = (organizacao: string) => ler<Perfis>(`${base(organizacao)}/perfis`);

export interface NovoUsuario {
  usuario: string;
  nome: string;
  unidadeIds: string[];
}

export const criarUsuario = (organizacao: string, corpo: NovoUsuario, motivo: string) =>
  executar<Credencial>("POST", `${base(organizacao)}/usuarios`, { ...corpo, motivo });

export const editarUsuario = (organizacao: string, id: string, nome: string, motivo: string) =>
  executar<undefined>("PUT", `${base(organizacao)}/usuarios/${id}`, { nome, motivo });

export const redefinirAcesso = (organizacao: string, id: string, motivo: string) =>
  executar<Credencial>("POST", `${base(organizacao)}/usuarios/${id}/redefinir-acesso`, { motivo });

export const desativarUsuario = (organizacao: string, id: string, motivo: string) =>
  executar<undefined>("POST", `${base(organizacao)}/usuarios/${id}/desativar`, { motivo });

export const definirDono = (organizacao: string, id: string, dono: boolean, motivo: string) =>
  executar<undefined>("POST", `${base(organizacao)}/usuarios/${id}/dono`, { dono, motivo });

export const aplicarModelo = (organizacao: string, chave: string, motivo: string) =>
  executar<{ perfilId: string | null }>("POST", `${base(organizacao)}/perfis/modelos`, { chave, motivo });

export const darPerfil = (organizacao: string, id: string, perfilId: string, motivo: string) =>
  executar<undefined>("POST", `${base(organizacao)}/usuarios/${id}/perfis/${perfilId}/atribuir`, { motivo });

export const tirarPerfil = (organizacao: string, id: string, perfilId: string, motivo: string) =>
  executar<undefined>("POST", `${base(organizacao)}/usuarios/${id}/perfis/${perfilId}/remover`, { motivo });
