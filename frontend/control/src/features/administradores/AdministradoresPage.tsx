import {
  Avatar,
  Button,
  DataTable,
  Icon,
  Notice,
  Skeleton,
  Tab,
  TabList,
  TabPanel,
  Tabs,
  Tag,
} from "@flow4tech/design-system";
import { useState } from "react";
import { type Resumo, useAdministradores } from "./api";
import { FichaDoAdministrador, SituacaoDoAdministrador } from "./FichaDoAdministrador";
import { quando } from "./formato";
import { MatrizDePerfis } from "./MatrizDePerfis";
import { NovoAdministrador } from "./NovoAdministrador";
import { nomeDoPerfil } from "./perfis";

/** The body of the "Administradores" screen: who enters the Control Tower and what each profile may do. The shell already checked `admin_plataforma:gerenciar`; the server checks it again on every call. */
export function AdministradoresPage() {
  const lista = useAdministradores();
  const [criando, setCriando] = useState(false);
  const [aberto, setAberto] = useState<string>();

  return (
    <>
      <div className="ct-acoes">
        <Button onClick={() => setCriando(true)}>
          <Icon name="plus" size={16} /> Novo administrador
        </Button>
      </div>
      <Tabs defaultValue="pessoas">
        <TabList aria-label="Administradores">
          <Tab value="pessoas">Pessoas</Tab>
          <Tab value="perfis">Perfis e permissões</Tab>
        </TabList>
        <TabPanel value="pessoas">
          {lista.data === undefined ? (
            lista.isError ? (
              <Notice
                tone="error"
                action={
                  <Button size="sm" onClick={() => void lista.refetch()}>
                    Tentar novamente
                  </Button>
                }
              >
                Não foi possível carregar os administradores.
              </Notice>
            ) : (
              <Skeleton rows={4} label="Carregando os administradores" />
            )
          ) : (
            <DataTable<Resumo>
              caption="Administradores"
              rows={lista.data}
              rowKey={(a) => a.id}
              tall
              rowState={(a) => (a.ativo ? undefined : "off")}
              onRowClick={(a) => setAberto(a.id)}
              columns={[
                {
                  key: "pessoa",
                  header: "Pessoa",
                  cell: (a) => (
                    <span className="ct-pessoa">
                      <Avatar name={a.nome} />
                      <span>
                        <b>{a.nome}</b>
                        <small>{a.email}</small>
                      </span>
                    </span>
                  ),
                },
                {
                  key: "perfil",
                  header: "Perfil",
                  cell: (a) => (
                    <>
                      {nomeDoPerfil(a.perfil)} {a.superAdmin ? <Tag>Protegida</Tag> : null}
                    </>
                  ),
                },
                {
                  key: "situacao",
                  header: "Situação",
                  cell: (a) => <SituacaoDoAdministrador ativo={a.ativo} pendente={a.pendente} />,
                },
                {
                  key: "login",
                  header: "Último login",
                  cell: (a) => (
                    <span className="ct-pessoa">
                      <span>
                        {quando(a.ultimoLoginEm)}
                        <small>{a.ultimoIp ?? ""}</small>
                      </span>
                    </span>
                  ),
                },
              ]}
            />
          )}
          <p className="ct-nota">
            A conta do super admin é protegida: ninguém a remove ou rebaixa. Criar ou alterar administrador pede a sua
            senha de novo.
          </p>
        </TabPanel>
        <TabPanel value="perfis">
          <MatrizDePerfis />
        </TabPanel>
      </Tabs>
      {criando ? <NovoAdministrador aoFechar={() => setCriando(false)} /> : null}
      {aberto ? <FichaDoAdministrador id={aberto} aoFechar={() => setAberto(undefined)} /> : null}
    </>
  );
}
