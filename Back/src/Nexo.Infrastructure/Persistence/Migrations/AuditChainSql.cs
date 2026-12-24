namespace Nexo.Infrastructure.Persistence.Migrations;

/// <summary>Reglas de la base que hacen inalterable la auditoría: solo se añade y cada registro queda sellado con el anterior.</summary>
internal static class AuditChainSql
{
    public const string Up = """
        -- Huella de un registro. Usa columnas explícitas y la hora en UTC para que el resultado no dependa de la sesión.
        CREATE FUNCTION audit_fingerprint(a audit_logs, seq bigint, previous_hash text) RETURNS text
        LANGUAGE sql STABLE SET search_path = public, pg_temp AS $$
            SELECT encode(sha256(convert_to(jsonb_build_array(seq, previous_hash, a.id, a.scope, a.category, a.company_id,
                to_char(a.occurred_at AT TIME ZONE 'UTC', 'YYYY-MM-DD"T"HH24:MI:SS.US'), a.user_id, a.user_name, a.action, a.description,
                a.entity_type, a.entity_id, a.changes, a.object_name, a.reason, a.result, a.ip_address, a.device, a.sensitive,
                a.automatic, a.group_id)::text, 'UTF8')), 'hex')
        $$;

        -- Sella cada registro al confirmar la transacción. El candado dura solo ese instante y deja la cadena en un único orden.
        CREATE FUNCTION audit_seal() RETURNS trigger
        LANGUAGE plpgsql SECURITY DEFINER SET search_path = public, pg_temp AS $$
        DECLARE last_seq bigint; last_hash text;
        BEGIN
            PERFORM pg_advisory_xact_lock(hashtext('nexo.audit.chain'));
            SELECT s.seq, s.hash INTO last_seq, last_hash FROM audit_seals s ORDER BY s.seq DESC LIMIT 1;
            IF last_seq IS NULL THEN
                SELECT c.anchor_seq, c.anchor_hash INTO last_seq, last_hash FROM audit_checks c ORDER BY c.id DESC LIMIT 1;
            END IF;
            last_seq := coalesce(last_seq, 0) + 1;
            last_hash := coalesce(last_hash, repeat('0', 64));
            INSERT INTO audit_seals (seq, audit_id, previous_hash, hash, sealed_at)
            VALUES (last_seq, NEW.id, last_hash, audit_fingerprint(NEW, last_seq, last_hash), clock_timestamp());
            RETURN NULL;
        END $$;

        -- Nadie edita ni borra, ni siquiera el rol propietario. Solo puede quitarse lo que pasó los dos años de conservación.
        CREATE FUNCTION audit_immutable() RETURNS trigger
        LANGUAGE plpgsql SET search_path = public, pg_temp AS $$
        BEGIN
            IF TG_OP = 'DELETE' AND (to_jsonb(OLD) ->> TG_ARGV[0])::timestamptz < now() - interval '2 years' THEN
                RETURN OLD;
            END IF;
            RAISE EXCEPTION 'La auditoría es inalterable: no se permite % en %.', TG_OP, TG_TABLE_NAME USING ERRCODE = 'insufficient_privilege';
        END $$;

        -- Recorre la cadena completa con una sola lectura y devuelve el primer problema.
        CREATE FUNCTION audit_verify(OUT total bigint, OUT head_seq bigint, OUT head_hash text, OUT problem text, OUT broken_id uuid)
        LANGUAGE plpgsql STABLE SET search_path = public, pg_temp AS $$
        DECLARE start_seq bigint; start_hash text; known_seq bigint; known_hash text; failed record;
        BEGIN
            SELECT c.anchor_seq, c.anchor_hash, c.head_seq, c.head_hash INTO start_seq, start_hash, known_seq, known_hash
            FROM audit_checks c ORDER BY c.id DESC LIMIT 1;
            start_seq := coalesce(start_seq, 0);
            start_hash := coalesce(start_hash, repeat('0', 64));
            SELECT count(*) INTO total FROM audit_logs;
            SELECT s.seq, s.hash INTO head_seq, head_hash FROM audit_seals s ORDER BY s.seq DESC LIMIT 1;
            head_seq := coalesce(head_seq, start_seq);
            head_hash := coalesce(head_hash, start_hash);

            SELECT * INTO failed FROM (
                SELECT s.seq, s.audit_id, CASE
                    WHEN s.seq <> lag(s.seq, 1, start_seq) OVER w + 1 THEN 'Falta un registro antes del número ' || s.seq || '.'
                    WHEN s.previous_hash <> lag(s.hash, 1, start_hash::varchar) OVER w THEN 'El registro número ' || s.seq || ' no enlaza con el anterior.'
                    WHEN a.id IS NULL THEN 'Se borró el registro número ' || s.seq || '.'
                    WHEN s.hash <> audit_fingerprint(a, s.seq, s.previous_hash) THEN 'Se modificó el registro número ' || s.seq || '.'
                END AS reason
                FROM audit_seals s LEFT JOIN audit_logs a ON a.id = s.audit_id
                WINDOW w AS (ORDER BY s.seq)
            ) x WHERE x.reason IS NOT NULL ORDER BY x.seq LIMIT 1;
            IF FOUND THEN
                problem := failed.reason;
                broken_id := failed.audit_id;
                RETURN;
            END IF;

            SELECT a.id INTO broken_id FROM audit_logs a WHERE NOT EXISTS (SELECT FROM audit_seals s WHERE s.audit_id = a.id)
            ORDER BY a.occurred_at LIMIT 1;
            IF FOUND THEN
                problem := 'Hay un registro sin sellar.';
                RETURN;
            END IF;

            IF known_seq > start_seq AND known_seq > head_seq THEN
                problem := 'Faltan los últimos registros: la cadena llegaba al número ' || known_seq || '.';
            ELSIF known_seq > start_seq AND NOT EXISTS (SELECT FROM audit_seals s WHERE s.seq = known_seq AND s.hash = known_hash) THEN
                problem := 'La cadena se volvió a calcular después de la última verificación.';
            END IF;
        END $$;

        -- Sella lo que ya existía, en orden de fecha.
        DO $$
        DECLARE entry audit_logs; n bigint := 0; previous text := repeat('0', 64); current text;
        BEGIN
            FOR entry IN SELECT * FROM audit_logs ORDER BY occurred_at, id LOOP
                n := n + 1;
                current := audit_fingerprint(entry, n, previous);
                INSERT INTO audit_seals (seq, audit_id, previous_hash, hash, sealed_at) VALUES (n, entry.id, previous, current, clock_timestamp());
                previous := current;
            END LOOP;
        END $$;

        CREATE CONSTRAINT TRIGGER audit_logs_seal AFTER INSERT ON audit_logs DEFERRABLE INITIALLY DEFERRED
            FOR EACH ROW EXECUTE FUNCTION audit_seal();
        CREATE TRIGGER audit_logs_immutable BEFORE UPDATE OR DELETE ON audit_logs FOR EACH ROW EXECUTE FUNCTION audit_immutable('occurred_at');
        CREATE TRIGGER audit_logs_no_truncate BEFORE TRUNCATE ON audit_logs FOR EACH STATEMENT EXECUTE FUNCTION audit_immutable();
        CREATE TRIGGER audit_seals_immutable BEFORE UPDATE OR DELETE ON audit_seals FOR EACH ROW EXECUTE FUNCTION audit_immutable('sealed_at');
        CREATE TRIGGER audit_seals_no_truncate BEFORE TRUNCATE ON audit_seals FOR EACH STATEMENT EXECUTE FUNCTION audit_immutable();
        CREATE TRIGGER audit_checks_immutable BEFORE UPDATE OR DELETE ON audit_checks FOR EACH ROW EXECUTE FUNCTION audit_immutable('checked_at');
        CREATE TRIGGER audit_checks_no_truncate BEFORE TRUNCATE ON audit_checks FOR EACH STATEMENT EXECUTE FUNCTION audit_immutable();

        REVOKE ALL ON FUNCTION audit_seal(), audit_verify() FROM PUBLIC;
        """;

    public const string Down = """
        DROP TRIGGER IF EXISTS audit_logs_seal ON audit_logs;
        DROP TRIGGER IF EXISTS audit_logs_immutable ON audit_logs;
        DROP TRIGGER IF EXISTS audit_logs_no_truncate ON audit_logs;
        DROP TABLE audit_checks;
        DROP TABLE audit_seals;
        DROP FUNCTION audit_verify();
        DROP FUNCTION audit_seal();
        DROP FUNCTION audit_immutable();
        DROP FUNCTION audit_fingerprint(audit_logs, bigint, text);
        """;
}
