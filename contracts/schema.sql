-- Falcon Assure schema. Tenant isolation: row-level security plus composite
-- foreign keys (FK checks bypass RLS, so (org_id, id) pairs stop cross-tenant links).
CREATE EXTENSION IF NOT EXISTS vector;

CREATE FUNCTION app_org() RETURNS int LANGUAGE sql STABLE AS
$$ SELECT nullif(current_setting('app.org_id', true), '')::int $$;

CREATE TABLE organizations (
  id serial PRIMARY KEY,
  name text NOT NULL,
  slug text NOT NULL UNIQUE,
  status text NOT NULL DEFAULT 'active' CHECK (status IN ('active','suspended')),
  plan text NOT NULL DEFAULT 'free',
  ai_enabled boolean NOT NULL DEFAULT true,
  ai_provider text NOT NULL DEFAULT 'claude' CHECK (ai_provider IN ('claude','ollama','mock')),
  ai_token_limit int NOT NULL DEFAULT 500000,
  is_demo boolean NOT NULL DEFAULT false,
  workflow jsonb NOT NULL DEFAULT '{"require_all_assessed": true, "require_all_approved": true, "separation_of_duties": true}',
  created_at timestamptz NOT NULL DEFAULT now()
);

CREATE TABLE roles (
  id serial PRIMARY KEY,
  org_id int NOT NULL REFERENCES organizations ON DELETE CASCADE,
  name text NOT NULL,
  permissions jsonb NOT NULL DEFAULT '{}',
  requires_mfa boolean NOT NULL DEFAULT false,
  is_system boolean NOT NULL DEFAULT false,
  UNIQUE (org_id, name), UNIQUE (org_id, id)
);

CREATE TABLE users (
  id serial PRIMARY KEY,
  org_id int REFERENCES organizations ON DELETE CASCADE,
  email text NOT NULL,
  name text NOT NULL,
  password_hash text NOT NULL,
  role_id int,
  is_platform_admin boolean NOT NULL DEFAULT false,
  mfa_secret text,
  mfa_enabled boolean NOT NULL DEFAULT false,
  failed_logins int NOT NULL DEFAULT 0,
  locked_until timestamptz,
  must_reset boolean NOT NULL DEFAULT false,
  attributes text[] NOT NULL DEFAULT '{}',
  language text NOT NULL DEFAULT 'en' CHECK (language IN ('en','fr')),
  active boolean NOT NULL DEFAULT true,
  created_at timestamptz NOT NULL DEFAULT now(),
  UNIQUE (org_id, id),
  FOREIGN KEY (org_id, role_id) REFERENCES roles (org_id, id)
);
CREATE UNIQUE INDEX users_email_key ON users (lower(email));

CREATE TABLE sessions (
  token_hash text PRIMARY KEY,
  user_id int NOT NULL REFERENCES users ON DELETE CASCADE,
  org_id int,
  csrf_token text NOT NULL,
  mfa_pending boolean NOT NULL DEFAULT false,
  expires_at timestamptz NOT NULL,
  created_at timestamptz NOT NULL DEFAULT now()
);

CREATE TABLE audit_log (
  id bigserial PRIMARY KEY,
  org_id int,
  user_id int,
  actor text,
  action text NOT NULL,
  entity_type text,
  entity_id text,
  before jsonb,
  after jsonb,
  ip text,
  at timestamptz NOT NULL DEFAULT now()
);
CREATE FUNCTION audit_is_append_only() RETURNS trigger LANGUAGE plpgsql AS
$$ BEGIN RAISE EXCEPTION 'audit_log is append-only'; END $$;
CREATE TRIGGER audit_no_change BEFORE UPDATE OR DELETE ON audit_log
  FOR EACH ROW EXECUTE FUNCTION audit_is_append_only();

-- Framework catalog. org_id NULL = shared catalog; otherwise a custom framework.
CREATE TABLE frameworks (
  id serial PRIMARY KEY,
  org_id int REFERENCES organizations ON DELETE CASCADE,
  key text NOT NULL,
  name text NOT NULL,
  version text NOT NULL,
  source text NOT NULL DEFAULT '',
  source_url text NOT NULL DEFAULT '',
  retrieved_on date,
  target_maturity int NOT NULL DEFAULT 3 CHECK (target_maturity BETWEEN 0 AND 5),
  UNIQUE NULLS NOT DISTINCT (org_id, key, version)
);
CREATE TABLE controls (
  id serial PRIMARY KEY,
  framework_id int NOT NULL REFERENCES frameworks ON DELETE CASCADE,
  org_id int REFERENCES organizations ON DELETE CASCADE,
  control_id text NOT NULL,
  family text NOT NULL DEFAULT '',
  title text NOT NULL,
  statement text NOT NULL DEFAULT '',
  guidance text NOT NULL DEFAULT '',
  parent_control_id text,
  sort int NOT NULL DEFAULT 0,
  withdrawn boolean NOT NULL DEFAULT false,
  UNIQUE (framework_id, control_id)
);
CREATE TABLE baselines (
  id serial PRIMARY KEY,
  framework_id int NOT NULL REFERENCES frameworks ON DELETE CASCADE,
  org_id int REFERENCES organizations ON DELETE CASCADE,
  name text NOT NULL,
  UNIQUE (framework_id, name)
);
CREATE TABLE baseline_controls (
  baseline_id int NOT NULL REFERENCES baselines ON DELETE CASCADE,
  control_pk int NOT NULL REFERENCES controls ON DELETE CASCADE,
  org_id int REFERENCES organizations ON DELETE CASCADE,
  PRIMARY KEY (baseline_id, control_pk)
);
CREATE TABLE mappings (
  id serial PRIMARY KEY,
  org_id int REFERENCES organizations ON DELETE CASCADE,
  source_control int NOT NULL REFERENCES controls ON DELETE CASCADE,
  target_control int NOT NULL REFERENCES controls ON DELETE CASCADE,
  relation text NOT NULL DEFAULT 'related',
  source_note text NOT NULL DEFAULT '',
  UNIQUE NULLS NOT DISTINCT (org_id, source_control, target_control)
);

CREATE TABLE systems (
  id serial PRIMARY KEY,
  org_id int NOT NULL REFERENCES organizations ON DELETE CASCADE,
  name text NOT NULL,
  description text NOT NULL DEFAULT '',
  scope text NOT NULL DEFAULT '',
  owner_id int,
  framework_id int NOT NULL REFERENCES frameworks,
  baseline_id int REFERENCES baselines,
  attributes text[] NOT NULL DEFAULT '{}',
  is_common_service boolean NOT NULL DEFAULT false,
  stage text NOT NULL DEFAULT 'scope' CHECK (stage IN ('scope','assess','review','authorize','authorized')),
  authorized_by int,
  authorized_at timestamptz,
  created_at timestamptz NOT NULL DEFAULT now(),
  UNIQUE (org_id, id),
  FOREIGN KEY (org_id, owner_id) REFERENCES users (org_id, id)
);

CREATE TABLE policies (
  id serial PRIMARY KEY,
  org_id int NOT NULL REFERENCES organizations ON DELETE CASCADE,
  name text NOT NULL,
  status text NOT NULL DEFAULT 'draft' CHECK (status IN ('draft','published','retired')),
  current_version int NOT NULL DEFAULT 1,
  owner_id int,
  review_due date,
  assessment_status text NOT NULL DEFAULT 'incomplete'
    CHECK (assessment_status IN ('incomplete','compliant','deficient')),
  maturity int CHECK (maturity BETWEEN 0 AND 5),
  created_at timestamptz NOT NULL DEFAULT now(),
  UNIQUE (org_id, id),
  FOREIGN KEY (org_id, owner_id) REFERENCES users (org_id, id)
);
CREATE TABLE policy_versions (
  id serial PRIMARY KEY,
  org_id int NOT NULL REFERENCES organizations ON DELETE CASCADE,
  policy_id int NOT NULL,
  version int NOT NULL,
  body text NOT NULL,
  ai_generated boolean NOT NULL DEFAULT false,
  created_by int,
  at timestamptz NOT NULL DEFAULT now(),
  UNIQUE (policy_id, version),
  FOREIGN KEY (org_id, policy_id) REFERENCES policies (org_id, id) ON DELETE CASCADE
);
CREATE TABLE policy_controls (
  org_id int NOT NULL REFERENCES organizations ON DELETE CASCADE,
  policy_id int NOT NULL,
  control_pk int NOT NULL REFERENCES controls,
  PRIMARY KEY (policy_id, control_pk),
  FOREIGN KEY (org_id, policy_id) REFERENCES policies (org_id, id) ON DELETE CASCADE
);

CREATE TABLE assessments (
  id serial PRIMARY KEY,
  org_id int NOT NULL REFERENCES organizations ON DELETE CASCADE,
  system_id int NOT NULL,
  control_pk int NOT NULL REFERENCES controls,
  status text NOT NULL DEFAULT 'incomplete'
    CHECK (status IN ('incomplete','compliant','deficient','not_applicable')),
  maturity int CHECK (maturity BETWEEN 0 AND 5),
  target_maturity int NOT NULL DEFAULT 3 CHECK (target_maturity BETWEEN 0 AND 5),
  priority boolean NOT NULL DEFAULT false,
  owner_id int,
  statement text NOT NULL DEFAULT '',
  review_state text NOT NULL DEFAULT 'draft' CHECK (review_state IN ('draft','in_review','approved')),
  approved_by int,
  approved_at timestamptz,
  inherited_from int,
  policy_id int,
  ai_generated boolean NOT NULL DEFAULT false,
  updated_at timestamptz NOT NULL DEFAULT now(),
  UNIQUE (system_id, control_pk), UNIQUE (org_id, id),
  FOREIGN KEY (org_id, system_id) REFERENCES systems (org_id, id) ON DELETE CASCADE,
  FOREIGN KEY (org_id, inherited_from) REFERENCES systems (org_id, id),
  FOREIGN KEY (org_id, owner_id) REFERENCES users (org_id, id),
  FOREIGN KEY (org_id, policy_id) REFERENCES policies (org_id, id)
);
CREATE TABLE assessment_history (
  id serial PRIMARY KEY,
  org_id int NOT NULL REFERENCES organizations ON DELETE CASCADE,
  assessment_id int NOT NULL,
  user_id int,
  snapshot jsonb NOT NULL,
  at timestamptz NOT NULL DEFAULT now(),
  FOREIGN KEY (org_id, assessment_id) REFERENCES assessments (org_id, id) ON DELETE CASCADE
);
CREATE TABLE comments (
  id serial PRIMARY KEY,
  org_id int NOT NULL REFERENCES organizations ON DELETE CASCADE,
  assessment_id int NOT NULL,
  user_id int,
  body text NOT NULL,
  at timestamptz NOT NULL DEFAULT now(),
  FOREIGN KEY (org_id, assessment_id) REFERENCES assessments (org_id, id) ON DELETE CASCADE
);
CREATE TABLE evidence (
  id serial PRIMARY KEY,
  org_id int NOT NULL REFERENCES organizations ON DELETE CASCADE,
  assessment_id int NOT NULL,
  filename text NOT NULL,
  content_type text NOT NULL,
  size int NOT NULL,
  sha256 text NOT NULL,
  storage_key text NOT NULL,
  text_content text NOT NULL DEFAULT '',
  uploaded_by int,
  at timestamptz NOT NULL DEFAULT now(),
  UNIQUE (org_id, id),
  FOREIGN KEY (org_id, assessment_id) REFERENCES assessments (org_id, id) ON DELETE CASCADE
);

CREATE TABLE risks (
  id serial PRIMARY KEY,
  org_id int NOT NULL REFERENCES organizations ON DELETE CASCADE,
  system_id int,
  title text NOT NULL,
  description text NOT NULL DEFAULT '',
  likelihood int NOT NULL CHECK (likelihood BETWEEN 1 AND 5),
  impact int NOT NULL CHECK (impact BETWEEN 1 AND 5),
  residual_likelihood int NOT NULL CHECK (residual_likelihood BETWEEN 1 AND 5),
  residual_impact int NOT NULL CHECK (residual_impact BETWEEN 1 AND 5),
  status text NOT NULL DEFAULT 'unaddressed'
    CHECK (status IN ('unaddressed','accepted','avoided','mitigated')),
  owner_id int,
  treatment text NOT NULL DEFAULT '',
  assessment_id int,
  created_at timestamptz NOT NULL DEFAULT now(),
  UNIQUE (org_id, id),
  FOREIGN KEY (org_id, system_id) REFERENCES systems (org_id, id) ON DELETE CASCADE,
  FOREIGN KEY (org_id, owner_id) REFERENCES users (org_id, id),
  FOREIGN KEY (org_id, assessment_id) REFERENCES assessments (org_id, id)
);

CREATE TABLE plans (
  id serial PRIMARY KEY,
  org_id int NOT NULL REFERENCES organizations ON DELETE CASCADE,
  system_id int,
  name text NOT NULL,
  description text NOT NULL DEFAULT '',
  owner_id int,
  created_at timestamptz NOT NULL DEFAULT now(),
  UNIQUE (org_id, id),
  FOREIGN KEY (org_id, system_id) REFERENCES systems (org_id, id) ON DELETE CASCADE,
  FOREIGN KEY (org_id, owner_id) REFERENCES users (org_id, id)
);
CREATE TABLE tasks (
  id serial PRIMARY KEY,
  org_id int NOT NULL REFERENCES organizations ON DELETE CASCADE,
  plan_id int NOT NULL,
  parent_id int,
  depends_on int,
  title text NOT NULL,
  assignee_id int,
  start_date date NOT NULL,
  due_date date NOT NULL CHECK (due_date >= start_date),
  status text NOT NULL DEFAULT 'todo' CHECK (status IN ('todo','doing','done')),
  is_milestone boolean NOT NULL DEFAULT false,
  resources text NOT NULL DEFAULT '',
  assessment_id int,
  risk_id int,
  UNIQUE (org_id, id),
  FOREIGN KEY (org_id, plan_id) REFERENCES plans (org_id, id) ON DELETE CASCADE,
  FOREIGN KEY (org_id, parent_id) REFERENCES tasks (org_id, id) ON DELETE CASCADE,
  FOREIGN KEY (org_id, depends_on) REFERENCES tasks (org_id, id),
  FOREIGN KEY (org_id, assignee_id) REFERENCES users (org_id, id),
  FOREIGN KEY (org_id, assessment_id) REFERENCES assessments (org_id, id),
  FOREIGN KEY (org_id, risk_id) REFERENCES risks (org_id, id)
);

CREATE TABLE snapshots (
  org_id int NOT NULL REFERENCES organizations ON DELETE CASCADE,
  day date NOT NULL,
  data jsonb NOT NULL,
  PRIMARY KEY (org_id, day)
);
CREATE TABLE notifications (
  id serial PRIMARY KEY,
  org_id int NOT NULL REFERENCES organizations ON DELETE CASCADE,
  user_id int NOT NULL,
  message text NOT NULL,
  link text NOT NULL DEFAULT '',
  is_read boolean NOT NULL DEFAULT false,
  at timestamptz NOT NULL DEFAULT now(),
  FOREIGN KEY (org_id, user_id) REFERENCES users (org_id, id) ON DELETE CASCADE
);
CREATE TABLE report_templates (
  id serial PRIMARY KEY,
  org_id int NOT NULL REFERENCES organizations ON DELETE CASCADE,
  name text NOT NULL,
  dataset text NOT NULL,
  fields text[] NOT NULL,
  filters jsonb NOT NULL DEFAULT '{}'
);
CREATE TABLE ai_drafts (
  id serial PRIMARY KEY,
  org_id int NOT NULL REFERENCES organizations ON DELETE CASCADE,
  user_id int,
  feature text NOT NULL,
  provider text NOT NULL,
  model text NOT NULL,
  prompt_version text NOT NULL,
  target jsonb NOT NULL DEFAULT '{}',
  output jsonb NOT NULL,
  outcome text NOT NULL DEFAULT 'draft' CHECK (outcome IN ('draft','accepted','edited','rejected')),
  tokens_in int NOT NULL DEFAULT 0,
  tokens_out int NOT NULL DEFAULT 0,
  at timestamptz NOT NULL DEFAULT now()
);
CREATE TABLE chunks (
  id serial PRIMARY KEY,
  org_id int REFERENCES organizations ON DELETE CASCADE,
  system_id int,
  source_type text NOT NULL,
  source_id int NOT NULL,
  label text NOT NULL,
  content text NOT NULL,
  embedding vector(256) NOT NULL
);
CREATE INDEX chunks_source ON chunks (source_type, source_id);
CREATE INDEX controls_fw ON controls (framework_id, sort);
CREATE INDEX assessments_system ON assessments (system_id);

-- ---------- Row-level security ----------
DO $$
DECLARE t text;
BEGIN
  FOREACH t IN ARRAY ARRAY['roles','users','sessions','systems','policies','policy_versions',
    'policy_controls','assessments','assessment_history','comments','evidence','risks','plans',
    'tasks','snapshots','notifications','report_templates','ai_drafts']
  LOOP
    EXECUTE format('ALTER TABLE %I ENABLE ROW LEVEL SECURITY', t);
    EXECUTE format('CREATE POLICY tenant ON %I USING (org_id = app_org()) WITH CHECK (org_id = app_org())', t);
  END LOOP;
  FOREACH t IN ARRAY ARRAY['frameworks','controls','baselines','baseline_controls','mappings','chunks']
  LOOP
    EXECUTE format('ALTER TABLE %I ENABLE ROW LEVEL SECURITY', t);
    EXECUTE format('CREATE POLICY read_shared ON %I FOR SELECT USING (org_id IS NULL OR org_id = app_org())', t);
    EXECUTE format('CREATE POLICY add_own ON %I FOR INSERT WITH CHECK (org_id = app_org())', t);
    EXECUTE format('CREATE POLICY edit_own ON %I FOR UPDATE USING (org_id = app_org()) WITH CHECK (org_id = app_org())', t);
    EXECUTE format('CREATE POLICY remove_own ON %I FOR DELETE USING (org_id = app_org())', t);
  END LOOP;
END $$;

ALTER TABLE organizations ENABLE ROW LEVEL SECURITY;
CREATE POLICY own_org ON organizations USING (id = app_org()) WITH CHECK (id = app_org());
ALTER TABLE audit_log ENABLE ROW LEVEL SECURITY;
CREATE POLICY audit_read ON audit_log FOR SELECT USING (org_id = app_org());
CREATE POLICY audit_add ON audit_log FOR INSERT WITH CHECK (org_id IS NULL OR org_id = app_org());

-- ---------- Narrow SECURITY DEFINER entry points (needed before a tenant is known) ----------
CREATE FUNCTION auth_find_user(p_email text) RETURNS TABLE (user_id int, org_id int)
LANGUAGE sql SECURITY DEFINER SET search_path = public AS
$$ SELECT id, org_id FROM users WHERE lower(email) = lower(p_email) $$;

CREATE FUNCTION auth_find_session(p_hash text) RETURNS TABLE (user_id int, org_id int)
LANGUAGE sql SECURITY DEFINER SET search_path = public AS
$$ SELECT user_id, org_id FROM sessions WHERE token_hash = p_hash AND expires_at > now() $$;

CREATE FUNCTION org_create(p_name text, p_slug text) RETURNS int
LANGUAGE sql SECURITY DEFINER SET search_path = public AS
$$ INSERT INTO organizations (name, slug) VALUES (p_name, p_slug) RETURNING id $$;

CREATE FUNCTION org_count() RETURNS bigint
LANGUAGE sql SECURITY DEFINER SET search_path = public AS
$$ SELECT count(*) FROM organizations $$;

-- Platform admins see organization metadata only, never compliance data.
CREATE FUNCTION platform_orgs(p_user int)
RETURNS TABLE (id int, name text, slug text, status text, plan text, users bigint, created_at timestamptz)
LANGUAGE sql SECURITY DEFINER SET search_path = public AS
$$ SELECT o.id, o.name, o.slug, o.status, o.plan,
          (SELECT count(*) FROM users u WHERE u.org_id = o.id), o.created_at
   FROM organizations o
   WHERE EXISTS (SELECT 1 FROM users a WHERE a.id = p_user AND a.is_platform_admin)
   ORDER BY o.id $$;

CREATE FUNCTION platform_set_org_status(p_user int, p_org int, p_status text) RETURNS boolean
LANGUAGE sql SECURITY DEFINER SET search_path = public AS
$$ WITH u AS (
     UPDATE organizations SET status = p_status
     WHERE id = p_org AND EXISTS (SELECT 1 FROM users a WHERE a.id = p_user AND a.is_platform_admin)
     RETURNING 1)
   SELECT EXISTS (SELECT 1 FROM u) $$;

-- Platform admins have no organization; these let their own session work under RLS.
CREATE POLICY platform_self ON users FOR SELECT
  USING (org_id IS NULL AND id = nullif(current_setting('app.user_id', true), '')::int);
CREATE POLICY platform_self_edit ON users FOR UPDATE
  USING (org_id IS NULL AND id = nullif(current_setting('app.user_id', true), '')::int)
  WITH CHECK (org_id IS NULL AND is_platform_admin);
CREATE POLICY platform_session ON sessions
  USING (org_id IS NULL AND user_id = nullif(current_setting('app.user_id', true), '')::int)
  WITH CHECK (org_id IS NULL AND user_id = nullif(current_setting('app.user_id', true), '')::int);

-- ---------- Least-privilege application role ----------
GRANT USAGE ON SCHEMA public TO falcon_app;
GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO falcon_app;
GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA public TO falcon_app;
REVOKE UPDATE, DELETE ON audit_log FROM falcon_app;
REVOKE INSERT, DELETE ON organizations FROM falcon_app;
