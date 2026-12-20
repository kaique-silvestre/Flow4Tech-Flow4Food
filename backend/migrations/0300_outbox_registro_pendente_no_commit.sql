-- F4-0265: the registration of an organization with pending events moves from the event INSERT to the COMMIT of the transaction that wrote the event.
-- Why: the trigger of migration 0011 took the registry row lock at the INSERT of each event and held it to the end of the transaction, while the audit chain takes
-- its advisory lock (PostgresAuditLog) at each audit record and also holds it to the end. A unit that wrote an event and then an audit record (the stock alert inside a
-- round) met a unit that wrote audit and then the event (opening a comanda) in the opposite order: PostgreSQL answered 40P01 and the API 500.
-- Now the registry row is the LAST lock a writer takes: a DEFERRABLE INITIALLY DEFERRED constraint trigger fires after every statement of the unit, at commit, and the
-- lock is held only until the commit finishes. Nothing waits for another lock after it, so it cannot close a cycle (lock order of the organization: ADR-003).
-- The no-lost-event guarantee is unchanged: the upsert still happens in the event's own transaction (before it becomes visible, the lock held through the commit),
-- so outbox_encerrar_pendencia() (row lock first, then the search for pending events, in a new statement) either waits for the writer and sees its event, or deletes
-- the row first and the writer's upsert re-creates it. The organization context (set_config is_local) lasts until the end of the transaction, so it is still set when
-- the trigger fires at commit; a failure at commit fails the commit, so the unit of work fails and the event is not stored.
-- The trigger function (outbox_registrar_pendente) is kept as it is. Migration 0011 is not edited.

DROP TRIGGER outbox_eventos_registrar_pendente ON outbox_eventos;

CREATE CONSTRAINT TRIGGER outbox_eventos_registrar_pendente
  AFTER INSERT ON outbox_eventos
  DEFERRABLE INITIALLY DEFERRED
  FOR EACH ROW EXECUTE FUNCTION outbox_registrar_pendente();
