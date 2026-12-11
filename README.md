# Applystart Exercise: Student Application Workflow

A small staff web app that replaces the Excel application tracker. Staff can import the legacy export, see which student applications are ready, and send ready ones to a simulated partner institution.

> **Status:** design spec. This section defines the business rules and the data model. Run instructions, import counts, report SQL and the other submission notes are marked *TBD* and get filled in as the build progresses.

## Contents
1. [Scope and stack](#1-scope-and-stack)
2. [Domain model](#2-domain-model)
3. [Application lifecycle](#3-application-lifecycle)
4. [Readiness rules](#4-readiness-rules)
5. [Legacy import](#5-legacy-import)
6. [Submission to the partner](#6-submission-to-the-partner)
7. [Application assessment (AI-assisted)](#7-application-assessment-ai-assisted)
8. [Program data and deadlines](#8-program-data-and-deadlines)
9. [Database report](#9-database-report)
10. [Running the system](#10-running-the-system) (TBD)
11. [Release, rollback and health checks](#11-release-rollback-and-health-checks) (TBD)
12. [Import results](#12-import-results) (TBD)
13. [AI assistants used](#13-ai-assistants-used) (TBD)
14. [Spend](#14-spend) (TBD)

## 1. Scope and stack

| Layer | Choice |
|---|---|
| Backend | ASP.NET Core (C#, .NET 10), minimal API |
| Database | PostgreSQL (Docker Compose) |
| Data access | Entity Framework Core (Npgsql provider), code-first migrations |
| Front end | React + Vite + TypeScript (SPA) |
| Partner simulator | Separate ASP.NET Core process with its own port, no shared code or database with the web app |
| Assessment | Claude API with a rule-based fallback |
| Program data | StudyQA public API (fallback sources in [section 8](#8-program-data-and-deadlines)) |

```mermaid
flowchart LR
    Staff([Staff member]) --> SPA[React SPA]
    SPA -->|/api| API[Applystart.Web<br/>ASP.NET Core]
    API --> DB[(PostgreSQL)]
    API -->|HTTP submit| Partner[Applystart.Partner<br/>simulated institution]
    API -->|sync programs| ProgramsAPI[(StudyQA API)]
    API -.->|assessment, optional| Claude[Claude API]
    Legacy[/Legacy .xlsx + files/] -->|read-only import| API
```

Design principles used throughout:
- **Staff should never have to piece things together.** Every "not ready" has a plain-language reason.
- **Never guess.** Ambiguous or invalid legacy data is reported, not silently fixed.
- **Re-runnable.** Importing the same export twice changes nothing the second time.
- **Server enforces rules.** The UI hides the Submit button for non-ready applications, but the API also refuses them.

## 2. Domain model

An **applicant** is a student. A **program** has a name and a deadline. A **student application** links exactly one applicant to exactly one program. An applicant can apply to many programs but only once per program.

```mermaid
erDiagram
    APPLICANT ||--o{ STUDENT_APPLICATION : "applies via"
    PROGRAM ||--o{ STUDENT_APPLICATION : "receives"
    PROGRAM ||--o{ PROGRAM_ALIAS : "known as"
    STUDENT_APPLICATION ||--o{ APPLICATION_FILE : "has"
    STUDENT_APPLICATION ||--o{ APPLICATION_NOTE : "has"
    STUDENT_APPLICATION ||--o| READINESS_RESULT : "latest check"
    STUDENT_APPLICATION ||--o{ SUBMISSION : "sent as"
    STUDENT_APPLICATION ||--o{ ASSESSMENT : "summarised by"
    IMPORT_RUN ||--o{ IMPORT_ISSUE : "reports"

    APPLICANT {
        uuid id PK
        text student_ref UK "canonical, e.g. S-001"
        text full_name
        text email UK "lower-case, nullable"
        text home_market
        timestamptz created_at
    }
    PROGRAM {
        uuid id PK
        text external_id UK "our stable key, e.g. seed:asu"
        int study_qa_id UK "StudyQA university id, nullable"
        text source_url "link back to StudyQA"
        timestamptz synced_at
        text name
        text country
        date deadline "required"
        text deadline_source "Api, ApiEstimated or Sample"
    }
    PROGRAM_ALIAS {
        uuid id PK
        uuid program_id FK
        text alias "normalised; unique per program"
    }
    STUDENT_APPLICATION {
        uuid id PK
        uuid applicant_id FK
        uuid program_id FK "nullable until resolved"
        text legacy_case_ref UK "e.g. A-1001"
        date tracked_since "nullable if invalid"
        date legacy_target_deadline "informational only"
        text legacy_progress "informational only"
        text lead_source
        text submission_status "NotSubmitted, Submitting, Accepted, ..."
        bool on_hold "staff-set, blocks readiness (R7)"
        text hold_reason "required when on hold"
        text hold_set_by "staff initials"
        timestamptz hold_set_at
        timestamptz created_at
        timestamptz updated_at
    }
    APPLICATION_FILE {
        uuid id PK
        uuid application_id FK
        text original_filename
        text stored_path "null if file missing"
        bigint size_bytes
        text sha256
        bool is_present
    }
    APPLICATION_NOTE {
        uuid id PK
        uuid application_id FK
        text legacy_note_ref UK "e.g. N-04"
        timestamptz logged_at "nullable if unparseable"
        text staff_initials
        text body
    }
    READINESS_RESULT {
        uuid application_id PK, FK
        bool is_ready
        jsonb results "per rule: pass/fail + message"
        timestamptz checked_at
    }
    SUBMISSION {
        uuid id PK
        uuid application_id FK
        uuid idempotency_key
        int attempt
        text outcome "accepted, rejected, timed_out, error"
        int http_status
        text partner_reference
        text detail
        timestamptz sent_at
    }
    ASSESSMENT {
        uuid id PK
        uuid application_id FK
        text source "claude or rules"
        jsonb findings "each cites note refs or fields"
        timestamptz generated_at
    }
    IMPORT_RUN {
        uuid id PK
        text source_filename
        text source_sha256
        timestamptz started_at
        timestamptz finished_at
        int imported
        int merged
        int rejected
        int unresolved
    }
    IMPORT_ISSUE {
        uuid id PK
        uuid import_run_id FK
        text sheet
        int source_row
        text subject_ref "case or note ref"
        text kind "merged, rejected, unresolved, orphan_note"
        text reason
    }
```

Key constraints:
- `UNIQUE (applicant_id, program_id)` on `student_application`: one application per applicant per program.
- `UNIQUE (legacy_case_ref)` and `UNIQUE (legacy_note_ref)`: these make the import repeatable.
- Files and notes always carry their `application_id`. The original filename is stored next to the stored path, so renaming on disk never loses what staff uploaded.
- Fields beyond the minimum, and why they exist: `home_market` and `lead_source` (growth analysis by region and channel), `tracked_since` (pipeline timing), `legacy_*` columns (audit trail back to the spreadsheet), `Submission` rows (an audit of every attempt, which is also what staff see), `ImportRun` (source hash and counts for traceability).

## 3. Application lifecycle

Two separate things describe an application, so they can never disagree:
- **Readiness** (Ready / Not ready) is stored in `readiness_result` and recomputed whenever the underlying data changes (every import and every edit). It is the only source of "ready".
- **`submission_status`** on the application tracks only what happened with the partner (`NotSubmitted`, `Submitting`, `Accepted`, `RejectedByPartner`, `Unconfirmed`, `Failed`).

The diagram below shows both together as the staff-facing status.

```mermaid
stateDiagram-v2
    [*] --> NotReady: imported, checks fail
    [*] --> Ready: imported, checks pass
    NotReady --> Ready: data fixed or re-imported, checks pass
    Ready --> NotReady: re-import or edit breaks a rule
    Ready --> Submitting: staff clicks Send
    Submitting --> Accepted: partner accepts
    Submitting --> RejectedByPartner: partner rejects
    Submitting --> Unconfirmed: timeout or network error
    Submitting --> Failed: unexpected partner error
    Unconfirmed --> Submitting: staff retries (same idempotency key)
    Failed --> Submitting: staff retries
    RejectedByPartner --> Submitting: staff reviews and sends again (new key)
    Accepted --> [*]
```

| Status | Meaning for staff | Can send? |
|---|---|---|
| NotReady | Something must be fixed first; reasons are listed | No |
| Ready | All blocking checks pass | Yes |
| Submitting | A request to the partner is in flight | No |
| Accepted | The partner confirmed receipt | No |
| RejectedByPartner | The partner refused; the reason is shown | Yes, after staff review (a rejection is a final answer, so a new attempt gets a **new** idempotency key) |
| Unconfirmed | No answer in time. **Not** the same as failed: the partner may have recorded it | Yes, retry is safe |
| Failed | The partner returned an unexpected error | Yes |

## 4. Readiness rules

An application is **Ready** only when **every blocking rule passes**. Only Ready applications can be submitted, and this is enforced by the API as well as the UI. Each rule has a stable ID and a staff-facing message, shown on the application and in the import results.

| ID | Blocking rule | Why | Staff-facing message when failing |
|---|---|---|---|
| R1 | The applicant has a full name **and** a contact email. | The partner needs to identify and contact the student. | "Add the student's name and email." |
| R2 | The application points to exactly one program, from the program list. | An ambiguous school name such as "UW" must not be guessed. | "Program is unclear. Choose the correct program." |
| R3 | The program deadline has not passed. | Sending after the deadline wastes the partner's time and the student's fee. | "The program deadline has passed." |
| R4 | At least one attached file is present on disk. | The partner expects documents. A filename in the tracker is not a file. | "No documents on file. Obtain the missing file." |
| R5 | All files listed in the tracker are present (no missing file). | A partial package should not go out silently. | "File X is listed but missing." |
| R6 | The record has no unresolved import issue (invalid date, conflicting identity). | Data we could not verify should not be sent. | "The import flagged this record. Resolve: *reason*." |
| R7 | Staff have not placed the application **on hold**. | Notes can say "hold before sending", but free text cannot stop a send. A hold is a deliberate, structured staff decision with a required reason. | "On hold: *reason*. Clear the hold before sending." |

Non-blocking **warnings** (shown, never block): the legacy "Target Deadline" differs from the program deadline; the program deadline is a sample date or an API estimate (`deadline_source` is `Sample` or `ApiEstimated`, warning W2); the tracker's legacy `Progress` value suggests missing documents (informational only, because it is free text).

What deliberately does **not** affect readiness:
- **Free-text notes and the AI assessment.** Notes are free text and may be outdated or contradictory. The assessment helps staff judge, but they decide ([section 7](#7-application-assessment-ai-assisted)). A note saying "hold for a decision" will show in the assessment, not in the readiness result. To actually stop an application, staff set a **hold** (R7), which is structured, has a mandatory reason, and records who set it and when. The import never sets or clears holds, and re-importing keeps them.
- The legacy `Progress` label.

```mermaid
flowchart TD
    A[Application] --> R1{R1 name and email?}
    R1 -- no --> NR[Not ready<br/>collect all failing reasons]
    R1 -- yes --> R2{R2 one resolved program?}
    R2 -- no --> NR
    R2 -- yes --> R3{R3 deadline in future?}
    R3 -- no --> NR
    R3 -- yes --> R4{R4 at least one file present?}
    R4 -- no --> NR
    R4 -- yes --> R5{R5 no listed file missing?}
    R5 -- no --> NR
    R5 -- yes --> R6{R6 no import issue?}
    R6 -- no --> NR
    R6 -- yes --> R7{R7 not on hold?}
    R7 -- no --> NR
    R7 -- yes --> READY[Ready]
```

The evaluator does not stop at the first failure. It runs all rules and returns every reason, so staff can fix everything in one pass.

## 5. Legacy import

Source: one workbook with two sheets, **Application Tracker** (one row per case) and **Staff Notes** (many notes per case), plus a `files/` folder of PDFs.

```mermaid
flowchart TD
    U[Staff picks file or bundled export] --> H[Hash source file<br/>open read-only]
    H --> S[Stage rows in memory]
    S --> N[Normalise<br/>refs, emails, dates, program names, filenames]
    N --> M{Match}
    M --> AP[Applicant by canonical ref then email]
    M --> PR[Program by alias table]
    M --> CA[Application by case ref]
    AP & PR & CA --> D{Safe to import?}
    D -- "yes" --> UP[Upsert in one DB transaction]
    D -- "duplicate row" --> MG[Merge, record as merged]
    D -- "identity unknown" --> RJ[Reject, record reason]
    D -- "ambiguous or invalid field" --> UN[Import row, flag unresolved]
    UP --> NT[Attach notes by case ref<br/>orphan notes reported]
    MG --> NT
    UN --> NT
    NT --> RC[Recompute readiness for every<br/>created or updated application]
    RC --> REP[Import report<br/>counts, issues, readiness results]
```

The source file is **never modified**. It is opened read-only and hashed (`import_run.source_sha256`), and the files are copied to the app's storage directory. Re-importing is safe because everything is an upsert keyed on `legacy_case_ref`, `legacy_note_ref` and the canonical student ref. A second run with the same file reports zero changes.

### Normalisation and mapping rules

| Field | Rule |
|---|---|
| Case Ref | Trim, upper-case. `" a-1001 "` becomes `A-1001`. This is the identity of an application. |
| Student Ref | Canonical form `S-###`. `S001` becomes `S-001`. |
| Email | Trim, lower-case. Used with the student ref to identify the applicant. |
| Applicant identity | Match on canonical student ref; the email must agree if present on both. A conflicting name or email for the same ref is flagged unresolved. A row with no ref, name and email is rejected. |
| Dates | Accepted: real Excel dates, `YYYY-MM-DD`, `DD Mon YYYY`, `Mon DD, YYYY`, `Mon DD YYYY HH:mm`. `MM/DD/YYYY` is accepted only when unambiguous (day > 12). Impossible dates such as `2027-02-30` or ambiguous slash dates are **unresolved**, never guessed. |
| School / Program | Normalised (case, punctuation, whitespace) then looked up in the alias table (for example `ASU` = Arizona State University, `Boston Univ.` = Boston University). An alias that maps to more than one program (`UW`: Seattle or Madison) is **unresolved**. |
| Target Deadline | Stored as `legacy_target_deadline`. Informational only. The program's own deadline is what matters. |
| Progress | Trimmed and stored as `legacy_progress`. Not used for decisions. |
| Documents | Split on newlines; each filename is looked up in `files/`. Found: stored with its original filename. Not found: stored with `is_present = false`, which feeds R4 and R5. |
| Notes | Matched to an application by normalised case ref; kept verbatim with note ref, time and initials. A note whose case ref does not exist is an **orphan note**: reported, not attached. |

### Outcome classes

| Outcome | Meaning | Example in this export |
|---|---|---|
| **Imported** | New record created | Most rows |
| **Merged** | Duplicate of a record already imported; combined, nothing lost | A-1003 appears twice; `a-1001` repeats A-1001 with different casing |
| **Rejected** | Cannot be imported safely; nothing is stored, reason is reported | A-1012 has no student identity |
| **Unresolved** | Imported, but a field needs a staff decision; flagged and fails R6 | A-1009 (ambiguous `UW`), A-1011 (invalid date), orphan note N-22 for A-1099 |

Final counts are recorded in [section 12](#12-import-results) after the first real run.

After the import finishes, readiness is checked automatically for every application the import created or updated, and the results appear on the import summary screen. There is no separate "run check" step.

## 6. Submission to the partner

The partner is a **separate HTTP listener** (`Applystart.Partner`) that simulates the receiving institution. It has its own port and in-memory store with a file log. It supports:

| Behaviour | Mode | What the listener does |
|---|---|---|
| Accept | `accept` (default) | Records the submission, answers `200` with a partner reference (`PR-xxxxxxxx`) |
| Reject | `reject` | Records it, answers `422` with a reason |
| Respond slowly | `slow` | Waits `SlowSeconds` (default 3 s), then accepts. Still inside the web app's 5 s patience |
| Time out | `timeout` | **Records the submission**, then answers `LateResponseSeconds` (default 30 s) too late. The web app gives up first, which is the realistic "did it arrive?" case |
| Record the same submission more than once | `duplicate`, or any repeated `Idempotency-Key` | Stores every arrival. Repeats get the **same reference** and are flagged `duplicate: true` |

The mode comes from the `X-Partner-Mode` request header (the submit API forwards an optional `partnerMode`), otherwise from a per-case default set with `PUT /config/modes/{caseRef}` on the listener, otherwise `accept`. `GET /submissions` lists everything the partner has received, and each receipt is also appended to `partner-log.jsonl`. The listener is a separate project with its own port (`5159`), no shared code and no database.

```mermaid
sequenceDiagram
    actor Staff
    participant SPA
    participant API as Applystart.Web
    participant DB as PostgreSQL
    participant P as Partner listener

    Staff->>SPA: Review application, click Send
    SPA->>API: POST /api/applications/{id}/submit
    API->>DB: Re-check readiness
    alt not ready
        API-->>SPA: 409 with reasons
    else ready
        API->>DB: status = Submitting, new Submission(idempotency_key)
        API->>P: POST /submissions (Idempotency-Key, 5 s timeout)
        alt accepted
            P-->>API: 200 accepted + partner reference
            API->>DB: outcome = accepted, status = Accepted
        else rejected
            P-->>API: 422 rejected + reason
            API->>DB: outcome = rejected, status = RejectedByPartner
        else slow or no answer
            P--xAPI: timeout
            API->>DB: outcome = timed_out, status = Unconfirmed
            Note over API,P: The partner may still have recorded it.<br/>Retry reuses the same key so duplicates are detectable.
        end
        API-->>SPA: outcome + submission history
    end
```

How outcomes are shown: every attempt is listed on the application with its time, outcome and detail. A timeout or an unreachable partner is labelled **"Not confirmed"**, never "Failed", because the partner may have received it. Only an unexpected partner error (for example HTTP 500) is "Failed".

Design decisions in the submit flow:
- **The server re-checks readiness at send time** and refuses with `409` plus the blocking reasons. A stale screen cannot send a not-ready application, and a hold (R7) stops a send immediately.
- **No automatic retry.** A timeout does not mean "not delivered", so retrying blindly could duplicate a submission. Staff retry on purpose, and the retry reuses the **same idempotency key** (when the previous attempt was unconfirmed), so the partner can recognise a repeat.
- **Double-click safe.** The application is claimed with an atomic `UPDATE ... WHERE submission_status = <observed>`. Of two simultaneous requests exactly one reaches the partner and the other gets `409`.
- **No stuck "Submitting".** The outcome is saved even if the browser disconnects, and a send marked in-flight for longer than twice the timeout is treated as interrupted and can be retried (with the same key).
- **Accepted is final.** A second send of an accepted application returns `409`.

API: `POST /api/applications/{id}/submit` (body optional: `{"partnerMode": "reject"}`) and `GET /api/applications/{id}/submissions` for the attempt history. HTTP `200` means the request was handled; the body says whether the partner accepted, rejected or did not answer.

## 7. Application assessment (AI-assisted)

Important updates are spread across several notes on one application (for example, a transcript is reported incomplete, replaced, and then confirmed complete in three separate notes). To save staff from re-reading the full history, **Get assessment** produces a short summary from the application record plus **all** of its notes.

Output sections:
- **Needs follow-up**: open items, taking later notes into account (a later note that closes an earlier request means that item is no longer open).
- **Conflicts or unclear information**: contradictory notes (for example one says a signed sponsor letter was found, another says it is unsigned), missing data, ambiguous values.
- **Evidence**: every finding cites the note refs (`N-04`) or fields (`program`, `email`) that support it. The server rejects any citation that does not exist on that application and drops uncited findings.

Boundaries:
- **Advisory only.** It never changes status, readiness or any data.
- Uses the Claude API when a key is configured. Without one (or if the call fails) a rule-based fallback runs, and the UI labels which source produced the result.
- Only synthetic data is ever sent. The API key stays in an environment variable or user secrets and is never committed.

## 8. Program data and deadlines

**Source: the [StudyQA open API](https://studyqa.com/api/docs)** (worldwide universities and programmes, JSON, OpenAPI 3.1, free, no key needed at low volume). I chose it after comparing alternatives: Hipolabs lists names only (no deadlines), and College Scorecard is US-only and needs a key. StudyQA's terms ask for a link back to its page for each item, so every program stores `source_url` and the UI should show it.

**What a "Program" is.** The legacy tracker's "School / Program" column names *universities* ("ASU", "UW Seattle"), so a `Program` here is a StudyQA **university**, not an individual degree. Each seeded program stores its StudyQA university id (`study_qa_id`), e.g. Arizona State University = 72841. `external_id` stays our own stable key (`seed:asu`), so re-seeding or importing never creates duplicates.

**How deadlines work** (`POST /api/programs/sync`, one run at a time):

| Situation | `deadline` | `deadline_source` | Readiness effect |
|---|---|---|---|
| StudyQA gives an `application_deadline` marked as a recurring estimate (almost all of them) | The nearest one **at least 30 days away** across the university's programmes | `ApiEstimated` | Warning W2: "estimated from last year's intake, confirm it" |
| StudyQA gives a confirmed deadline | Same | `Api` | None |
| StudyQA publishes none (or the call fails) | The existing deadline is **kept**, never wiped | `Sample` (the seeded placeholder) | Warning W2: "sample date" |

Why "at least 30 days away": the first live run picked 2026-12-15 (four days out) for most schools, because *some* programme there closes soon. That is not a realistic target and would flip applications to "deadline passed" within days, so `StudyQa:MinLeadDays` (default 30) skips imminent dates. It remains a proxy: the nearest intake of *any* programme at the university, not the student's own programme. The tracker's own target date is kept as `legacy_target_deadline`, and warning W1 flags when it differs.

**Behaviour you can rely on**
- Whenever a deadline changes, readiness is recomputed for the affected applications immediately (a passed deadline fails R3).
- Idempotent: a second sync reports `Unchanged`.
- Rate-limit aware: the free tier allows 60 requests an hour per IP and a sync uses 12 (two per university). On HTTP 429 the run stops, keeps what it already saved, and reports `RateLimited` and `Skipped` per program instead of failing.
- Offline-safe: the seed (six programs, with aliases and sample deadlines) means the app and the import work without the API.
- **Credentials:** none needed. If you request a higher-limit key from StudyQA, set `StudyQa__ApiKey` via `dotnet user-secrets` or an environment variable (see `.env.example`). It is sent as `X-Api-Key` and never committed.
- Aliases: `program_alias` maps legacy spellings (`ASU`, `UW Seattle`, `Boston Univ.`) to programs. `UW` is deliberately mapped to two programs, so it is reported as ambiguous.

`GET /api/programs` lists programs with deadline, source and the StudyQA link.

## 9. Database report

After the import, a report is produced directly from the database. For each program:

| Column | Definition |
|---|---|
| Student applications | Count of applications for the program |
| Ready | Count whose latest readiness result is ready |
| Not ready | Total minus ready |
| More than one file | Count of applications with 2 or more attached files |
| Applicants also applying elsewhere | Count of the program's applicants who have an application to at least one other program |

Plus a per-applicant table with readiness status: each applicant's applications, and a summary of *all ready*, *some ready* or *none ready*.

The SQL queries will be added here once the schema is final (*TBD*).

## 10. Running the system

*TBD:* prerequisites, `docker compose up`, starting the web app, partner listener and SPA, how to try the workflow end to end.

## 11. Release, rollback and health checks

*TBD:* release steps, migration rollback, health endpoints.

## 12. Import results

Source: `data/legacy/Applystart_Synthetic_Legacy_Export.xlsx` (16 tracker rows, 22 notes, 15 file references, 15 PDFs in `files/`). The first import on an empty database reports:

| Outcome | Count | Records |
|---|---|---|
| **Imported** | 13 applications (12 applicants, 20 notes, 15 file rows of which 14 are present) | A-1001 to A-1011, A-1013, A-1014 |
| **Merged** | 2 duplicate rows | A-1003 (repeated row) and `a-1001` (same case, different casing and refs) |
| **Rejected** | 1 row | A-1012 (no student identity). Its note N-19 and file `A-1012.pdf` are reported as orphans |
| **Unresolved** | 4 records | A-1009 (`UW` is ambiguous), A-1011 (invalid date 2027-02-30), notes N-19 and N-22 (no importable application) |

Running the import a second time reports **0 imported, 0 updated, 13 unchanged**. *Merged*, *rejected* and *unresolved* describe the source file, so they repeat on every run. Only *imported* and *updated* measure change.

Readiness after import (checked automatically): **9 ready, 4 not ready**.

| Application | Blockers |
|---|---|
| A-1008 | R4, R5: its only file is not in the export folder |
| A-1009 | R2, R6: program unclear |
| A-1010 | R1: no email |
| A-1011 | R6: invalid date flagged by the import |

Reproduce: `curl -X POST http://localhost:5181/api/import/bundled` or run the integration tests (`dotnet test`), which assert these numbers.

## 13. AI assistants used

*TBD:* tools, what they affected, conversation excerpts, and one suggestion that was changed or rejected.

## 14. Spend

*TBD.*
