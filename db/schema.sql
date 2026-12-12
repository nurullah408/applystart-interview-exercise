--
-- PostgreSQL database dump
--

\restrict p8qGmJaCyNgicEFhEsvkp4RbiRT9Ga5ruVaAFr2FDjWGaLeWaPQb8ggnNeAIAHI

-- Dumped from database version 17.12 (Debian 17.12-1.pgdg13+1)
-- Dumped by pg_dump version 17.12 (Debian 17.12-1.pgdg13+1)

SET statement_timeout = 0;
SET lock_timeout = 0;
SET idle_in_transaction_session_timeout = 0;
SET transaction_timeout = 0;
SET client_encoding = 'UTF8';
SET standard_conforming_strings = on;
SELECT pg_catalog.set_config('search_path', '', false);
SET check_function_bodies = false;
SET xmloption = content;
SET client_min_messages = warning;
SET row_security = off;

SET default_tablespace = '';

SET default_table_access_method = heap;

--
-- Name: __EFMigrationsHistory; Type: TABLE; Schema: public; Owner: -
--

CREATE TABLE public."__EFMigrationsHistory" (
    migration_id character varying(150) NOT NULL,
    product_version character varying(32) NOT NULL
);


--
-- Name: applicants; Type: TABLE; Schema: public; Owner: -
--

CREATE TABLE public.applicants (
    id uuid NOT NULL,
    student_ref text NOT NULL,
    full_name text,
    email text,
    home_market text,
    created_at timestamp with time zone NOT NULL
);


--
-- Name: application_files; Type: TABLE; Schema: public; Owner: -
--

CREATE TABLE public.application_files (
    id uuid NOT NULL,
    application_id uuid NOT NULL,
    original_filename text NOT NULL,
    stored_path text,
    size_bytes bigint NOT NULL,
    sha256 text,
    is_present boolean NOT NULL
);


--
-- Name: application_notes; Type: TABLE; Schema: public; Owner: -
--

CREATE TABLE public.application_notes (
    id uuid NOT NULL,
    application_id uuid NOT NULL,
    legacy_note_ref text NOT NULL,
    logged_at timestamp with time zone,
    staff_initials text,
    body text NOT NULL
);


--
-- Name: assessments; Type: TABLE; Schema: public; Owner: -
--

CREATE TABLE public.assessments (
    id uuid NOT NULL,
    application_id uuid NOT NULL,
    source text NOT NULL,
    findings jsonb NOT NULL,
    generated_at timestamp with time zone NOT NULL,
    fallback_reason text,
    input_hash text DEFAULT ''::text NOT NULL,
    input_tokens bigint,
    model text,
    output_tokens bigint
);


--
-- Name: import_issues; Type: TABLE; Schema: public; Owner: -
--

CREATE TABLE public.import_issues (
    id uuid NOT NULL,
    import_run_id uuid NOT NULL,
    sheet text NOT NULL,
    source_row integer NOT NULL,
    subject_ref text,
    kind text NOT NULL,
    reason text NOT NULL,
    source jsonb
);


--
-- Name: import_runs; Type: TABLE; Schema: public; Owner: -
--

CREATE TABLE public.import_runs (
    id uuid NOT NULL,
    source_filename text NOT NULL,
    source_sha256 text NOT NULL,
    started_at timestamp with time zone NOT NULL,
    finished_at timestamp with time zone,
    imported integer NOT NULL,
    merged integer NOT NULL,
    rejected integer NOT NULL,
    unresolved integer NOT NULL,
    unchanged integer DEFAULT 0 NOT NULL,
    updated integer DEFAULT 0 NOT NULL
);


--
-- Name: program_aliases; Type: TABLE; Schema: public; Owner: -
--

CREATE TABLE public.program_aliases (
    id uuid NOT NULL,
    program_id uuid NOT NULL,
    alias text NOT NULL
);


--
-- Name: programs; Type: TABLE; Schema: public; Owner: -
--

CREATE TABLE public.programs (
    id uuid NOT NULL,
    external_id text NOT NULL,
    name text NOT NULL,
    country text,
    deadline date NOT NULL,
    deadline_source text NOT NULL,
    source_url text,
    study_qa_id integer,
    synced_at timestamp with time zone
);


--
-- Name: readiness_results; Type: TABLE; Schema: public; Owner: -
--

CREATE TABLE public.readiness_results (
    application_id uuid NOT NULL,
    is_ready boolean NOT NULL,
    results jsonb NOT NULL,
    checked_at timestamp with time zone NOT NULL
);


--
-- Name: student_applications; Type: TABLE; Schema: public; Owner: -
--

CREATE TABLE public.student_applications (
    id uuid NOT NULL,
    applicant_id uuid NOT NULL,
    program_id uuid,
    legacy_case_ref text NOT NULL,
    tracked_since date,
    legacy_target_deadline date,
    legacy_progress text,
    lead_source text,
    submission_status text NOT NULL,
    created_at timestamp with time zone NOT NULL,
    updated_at timestamp with time zone NOT NULL,
    hold_reason text,
    hold_set_at timestamp with time zone,
    hold_set_by text,
    on_hold boolean DEFAULT false NOT NULL
);


--
-- Name: submissions; Type: TABLE; Schema: public; Owner: -
--

CREATE TABLE public.submissions (
    id uuid NOT NULL,
    application_id uuid NOT NULL,
    idempotency_key uuid NOT NULL,
    attempt integer NOT NULL,
    outcome text,
    http_status integer,
    partner_reference text,
    detail text,
    sent_at timestamp with time zone NOT NULL
);


--
-- Name: __EFMigrationsHistory pk___ef_migrations_history; Type: CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public."__EFMigrationsHistory"
    ADD CONSTRAINT pk___ef_migrations_history PRIMARY KEY (migration_id);


--
-- Name: applicants pk_applicants; Type: CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.applicants
    ADD CONSTRAINT pk_applicants PRIMARY KEY (id);


--
-- Name: application_files pk_application_files; Type: CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.application_files
    ADD CONSTRAINT pk_application_files PRIMARY KEY (id);


--
-- Name: application_notes pk_application_notes; Type: CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.application_notes
    ADD CONSTRAINT pk_application_notes PRIMARY KEY (id);


--
-- Name: assessments pk_assessments; Type: CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.assessments
    ADD CONSTRAINT pk_assessments PRIMARY KEY (id);


--
-- Name: import_issues pk_import_issues; Type: CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.import_issues
    ADD CONSTRAINT pk_import_issues PRIMARY KEY (id);


--
-- Name: import_runs pk_import_runs; Type: CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.import_runs
    ADD CONSTRAINT pk_import_runs PRIMARY KEY (id);


--
-- Name: program_aliases pk_program_aliases; Type: CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.program_aliases
    ADD CONSTRAINT pk_program_aliases PRIMARY KEY (id);


--
-- Name: programs pk_programs; Type: CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.programs
    ADD CONSTRAINT pk_programs PRIMARY KEY (id);


--
-- Name: readiness_results pk_readiness_results; Type: CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.readiness_results
    ADD CONSTRAINT pk_readiness_results PRIMARY KEY (application_id);


--
-- Name: student_applications pk_student_applications; Type: CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.student_applications
    ADD CONSTRAINT pk_student_applications PRIMARY KEY (id);


--
-- Name: submissions pk_submissions; Type: CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.submissions
    ADD CONSTRAINT pk_submissions PRIMARY KEY (id);


--
-- Name: ix_applicants_email; Type: INDEX; Schema: public; Owner: -
--

CREATE UNIQUE INDEX ix_applicants_email ON public.applicants USING btree (email);


--
-- Name: ix_applicants_student_ref; Type: INDEX; Schema: public; Owner: -
--

CREATE UNIQUE INDEX ix_applicants_student_ref ON public.applicants USING btree (student_ref);


--
-- Name: ix_application_files_application_id_original_filename; Type: INDEX; Schema: public; Owner: -
--

CREATE UNIQUE INDEX ix_application_files_application_id_original_filename ON public.application_files USING btree (application_id, original_filename);


--
-- Name: ix_application_notes_application_id; Type: INDEX; Schema: public; Owner: -
--

CREATE INDEX ix_application_notes_application_id ON public.application_notes USING btree (application_id);


--
-- Name: ix_application_notes_legacy_note_ref; Type: INDEX; Schema: public; Owner: -
--

CREATE UNIQUE INDEX ix_application_notes_legacy_note_ref ON public.application_notes USING btree (legacy_note_ref);


--
-- Name: ix_assessments_application_id_generated_at; Type: INDEX; Schema: public; Owner: -
--

CREATE INDEX ix_assessments_application_id_generated_at ON public.assessments USING btree (application_id, generated_at);


--
-- Name: ix_import_issues_import_run_id; Type: INDEX; Schema: public; Owner: -
--

CREATE INDEX ix_import_issues_import_run_id ON public.import_issues USING btree (import_run_id);


--
-- Name: ix_program_aliases_program_id_alias; Type: INDEX; Schema: public; Owner: -
--

CREATE UNIQUE INDEX ix_program_aliases_program_id_alias ON public.program_aliases USING btree (program_id, alias);


--
-- Name: ix_programs_external_id; Type: INDEX; Schema: public; Owner: -
--

CREATE UNIQUE INDEX ix_programs_external_id ON public.programs USING btree (external_id);


--
-- Name: ix_programs_study_qa_id; Type: INDEX; Schema: public; Owner: -
--

CREATE UNIQUE INDEX ix_programs_study_qa_id ON public.programs USING btree (study_qa_id);


--
-- Name: ix_student_applications_applicant_id_program_id; Type: INDEX; Schema: public; Owner: -
--

CREATE UNIQUE INDEX ix_student_applications_applicant_id_program_id ON public.student_applications USING btree (applicant_id, program_id);


--
-- Name: ix_student_applications_legacy_case_ref; Type: INDEX; Schema: public; Owner: -
--

CREATE UNIQUE INDEX ix_student_applications_legacy_case_ref ON public.student_applications USING btree (legacy_case_ref);


--
-- Name: ix_student_applications_program_id; Type: INDEX; Schema: public; Owner: -
--

CREATE INDEX ix_student_applications_program_id ON public.student_applications USING btree (program_id);


--
-- Name: ix_submissions_application_id_attempt; Type: INDEX; Schema: public; Owner: -
--

CREATE INDEX ix_submissions_application_id_attempt ON public.submissions USING btree (application_id, attempt);


--
-- Name: application_files fk_application_files_student_applications_application_id; Type: FK CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.application_files
    ADD CONSTRAINT fk_application_files_student_applications_application_id FOREIGN KEY (application_id) REFERENCES public.student_applications(id) ON DELETE CASCADE;


--
-- Name: application_notes fk_application_notes_student_applications_application_id; Type: FK CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.application_notes
    ADD CONSTRAINT fk_application_notes_student_applications_application_id FOREIGN KEY (application_id) REFERENCES public.student_applications(id) ON DELETE CASCADE;


--
-- Name: assessments fk_assessments_student_applications_application_id; Type: FK CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.assessments
    ADD CONSTRAINT fk_assessments_student_applications_application_id FOREIGN KEY (application_id) REFERENCES public.student_applications(id) ON DELETE CASCADE;


--
-- Name: import_issues fk_import_issues_import_runs_import_run_id; Type: FK CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.import_issues
    ADD CONSTRAINT fk_import_issues_import_runs_import_run_id FOREIGN KEY (import_run_id) REFERENCES public.import_runs(id) ON DELETE CASCADE;


--
-- Name: program_aliases fk_program_aliases_programs_program_id; Type: FK CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.program_aliases
    ADD CONSTRAINT fk_program_aliases_programs_program_id FOREIGN KEY (program_id) REFERENCES public.programs(id) ON DELETE CASCADE;


--
-- Name: readiness_results fk_readiness_results_student_applications_application_id; Type: FK CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.readiness_results
    ADD CONSTRAINT fk_readiness_results_student_applications_application_id FOREIGN KEY (application_id) REFERENCES public.student_applications(id) ON DELETE CASCADE;


--
-- Name: student_applications fk_student_applications_applicants_applicant_id; Type: FK CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.student_applications
    ADD CONSTRAINT fk_student_applications_applicants_applicant_id FOREIGN KEY (applicant_id) REFERENCES public.applicants(id) ON DELETE CASCADE;


--
-- Name: student_applications fk_student_applications_programs_program_id; Type: FK CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.student_applications
    ADD CONSTRAINT fk_student_applications_programs_program_id FOREIGN KEY (program_id) REFERENCES public.programs(id) ON DELETE RESTRICT;


--
-- Name: submissions fk_submissions_student_applications_application_id; Type: FK CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.submissions
    ADD CONSTRAINT fk_submissions_student_applications_application_id FOREIGN KEY (application_id) REFERENCES public.student_applications(id) ON DELETE CASCADE;


--
-- PostgreSQL database dump complete
--

\unrestrict p8qGmJaCyNgicEFhEsvkp4RbiRT9Ga5ruVaAFr2FDjWGaLeWaPQb8ggnNeAIAHI

