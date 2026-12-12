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
15. [To do](#15-to-do)

## 1. Scope and stack

| Layer | Choice |
|---|---|
| Backend | ASP.NET Core (C#, .NET 10), minimal API |
| Database | PostgreSQL (Docker Compose) |
| Data access | Entity Framework Core (Npgsql provider), code-first migrations |
| Front end | React + Vite + TypeScript (SPA), Tailwind CSS v4 and shadcn/ui, with a design system in `web/src/styles/` |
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

Important updates are spread across several notes on one application (for example, a transcript is reported incomplete, replaced, and then confirmed complete in three separate notes). So staff do not have to re-read the whole history each time, **Get assessment** produces a short summary from the application record plus **all** of its notes.

> **Status: the live Claude integration is not done yet.** Everything around the model call is built and tested: input building, the output schema, citation checking, caching, the rule-based fallback, and the readiness-isolation guarantee. The tests use a fake provider, so **no live call to the Claude API has been made yet**. Until a credential is configured the endpoint returns the rule-based summary, clearly labelled `Rules` with the reason. Remaining work:
> 1. Configure a credential (see "Credentials" below) and run it on a few applications (for example A-1001, A-1002, A-1006 and A-1013).
> 2. Review the real output: do the findings cite the right notes, does it avoid readiness advice, does it handle the superseded transcript notes on A-1001 and the same-timestamp conflict on A-1002 correctly? Tune the prompt, model or effort if not, and bump `AssessmentOptions.PromptVersion` when the prompt changes.
> 3. Record the token counts and cost in [section 14](#14-spend) and the example conversation in [section 13](#13-ai-assistants-used).

`POST /api/applications/{id}/assessment` generates one (`?refresh=true` forces a new call), and `GET` on the same path returns the latest.

**Output.** A two-sentence overview and three lists, each finding with its evidence:
- **followUps**: items still open after reading *all* notes in order (a later note that closes an earlier request means that item is no longer open).
- **conflicts**: notes that contradict each other, or contradict the record. Notes with the same timestamp are not ordered, so the model is told never to assume which came later (N-04 and N-05 on A-1002 are exactly this case).
- **unclear**: information that is missing or ambiguous.
- **evidence** on every finding: note refs (`N-04`) or record fields (`applicant.email`, `program`, `files`, `tracked_since`, `legacy_progress`, `legacy_target_deadline`, `hold`, `import_issues`).

**It cannot affect readiness, and that is built in rather than promised.**
- The result type has no readiness, status or "send" field, so there is nothing for the UI or the server to confuse with the readiness result. The prompt also forbids readiness advice.
- `AssessmentService` has no dependency on the readiness service and only ever inserts into `assessments`. A test asserts that the stored readiness row (result, rule JSON and `checked_at`), the hold flag and the submission status are identical before and after an assessment, using A-1013, which is Ready although its note says "Hold".
- Example: A-1013's note N-20 ("Hold for a decision before sending anything") shows up as a follow-up in the assessment while readiness stays green. To actually stop it, staff set a hold (R7).

**How the input is built.** One application only: its record fields, whether each file is present, its unresolved import issues, and its notes in chronological order with ref, time and initials. Another application of the same student is **never** included, because notes can say not to carry updates across (N-12 on A-1006: "don't carry over updates from the Arizona application"). Note text is sent as delimited data inside `<application_data>` tags, and the system prompt says it is data, never instructions.

**Citations are checked on the server.** The model may cite only notes and fields that exist on that application. Any other citation is removed, and a finding left with no evidence is dropped, with a count shown to staff (`droppedFindings`). An unsupported claim is worse than no claim.

**Claude, and what happens without it**
- Model: `claude-opus-5-5` through the official Anthropic SDK, with structured outputs (a strict JSON schema), effort `medium`, adaptive thinking, and the server-side refusal fallback. Model and effort are configurable under `Assessment:` in `appsettings.json`.
- A rough cost is a few cents per assessment (about 2K tokens in and 1-2K out at $4 / $20 per million), and every result stores its input and output token counts. The same input is served from the stored result instead of calling again. Any change to a note, field or hold changes the input hash, so a stale answer is never reused.
- **Any** failure falls back to a deterministic rule-based summary: no credentials, network error, timeout, refusal, truncated output, or an unreadable answer. The result is labelled `Rules`, with the reason, so staff never mistake it for the AI summary. A fallback result is not cached, so the next click tries Claude again.
- The rule-based summary is deliberately simple. It flags record gaps (missing email, unresolved program, missing file, hold, import issues), notes that read as open items, and notes written at the same moment by different people that use opposite wording (signed / unsigned). **It cannot tell that a later note closed an earlier request.** Where it sees both kinds of note it says so, and tells staff to read the history.
- **Credentials:** nothing is sent unless a credential source exists. Use `ant auth login` (a profile), or `ANTHROPIC_API_KEY`, or `dotnet user-secrets set "Assessment:ApiKey" "..."`. Never commit a key. Only synthetic data is ever sent.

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

`GET /api/programs?search=&page=&pageSize=` lists programs a page at a time (search matches the name, the country, or any spelling staff use such as `ASU`; the database does the searching and paging) with deadline, source, the StudyQA link and how many applications depend on each. `GET /api/programs/{id}` returns one program's detail: its deadline and source, the spreadsheet spellings that map to it (marking the ambiguous ones and naming the other program they also match), and every application to it with readiness.

## 9. Database report

Produced straight from the database after the import, with plain SQL. The same files in `db/` are embedded in the app and served at `GET /api/report`, and a test fails if this README ever stops matching them. Run them with `docker exec -i applystart-db psql -U applystart < db/report_programs.sql`.

### 9.1 Per program

| Column | Definition |
|---|---|
| `applications` | Student applications to the program |
| `ready` / `not_ready` | By the latest stored readiness result (`readiness_results`), the same source the app uses. They always add up to `applications` |
| `with_multiple_files` | Applications with **more than one file present** on disk (a listed-but-missing file does not count) |
| `applicants_also_elsewhere` | Distinct applicants of this program who also have an application to at least one **other** program |
| `multi_file_applicants_also_elsewhere` | The same, restricted to applicants whose application to this program has more than one file |

Interpretation notes: the brief asks "how many have more than one file, and how many of those applicants also have a student application to another program". "Those applicants" can mean the program's applicants (`applicants_also_elsewhere`) or only the multi-file ones (`multi_file_applicants_also_elsewhere`). Both are reported, so either reading is answered. Applications whose program could not be resolved appear on a separate `(program not resolved)` row, so nothing silently drops out of the totals.

```sql
-- Report 1: one row per program.
-- "Ready" is the latest stored readiness result (readiness_results), the same source the app uses.
-- "More than one file" counts files that are actually present on disk.
-- "Applicants also applying elsewhere" counts distinct applicants of the program who have an
-- application to at least one OTHER (resolved) program. The last column answers the narrower reading of the
-- brief: only applicants whose application to this program has more than one file.
WITH app AS (
    SELECT sa.id,
           sa.applicant_id,
           sa.program_id,
           COALESCE(rr.is_ready, false) AS is_ready,
           (SELECT count(*) FROM application_files f
             WHERE f.application_id = sa.id AND f.is_present) AS file_count,
           EXISTS (SELECT 1 FROM student_applications o
                    WHERE o.applicant_id = sa.applicant_id
                      AND o.program_id IS NOT NULL
                      AND o.program_id IS DISTINCT FROM sa.program_id) AS applies_elsewhere
      FROM student_applications sa
      LEFT JOIN readiness_results rr ON rr.application_id = sa.id
)
SELECT p.name                                              AS program,
       count(a.id)                                         AS applications,
       count(a.id) FILTER (WHERE a.is_ready)               AS ready,
       count(a.id) FILTER (WHERE NOT a.is_ready)           AS not_ready,
       count(a.id) FILTER (WHERE a.file_count > 1)         AS with_multiple_files,
       count(DISTINCT a.applicant_id) FILTER (WHERE a.applies_elsewhere) AS applicants_also_elsewhere,
       count(DISTINCT a.applicant_id) FILTER (WHERE a.applies_elsewhere AND a.file_count > 1)
                                                           AS multi_file_applicants_also_elsewhere
  FROM programs p
  LEFT JOIN app a ON a.program_id = p.id
 GROUP BY p.id, p.name
UNION ALL
-- Applications whose program could not be resolved must not vanish from the report.
SELECT '(program not resolved)',
       count(a.id),
       count(a.id) FILTER (WHERE a.is_ready),
       count(a.id) FILTER (WHERE NOT a.is_ready),
       count(a.id) FILTER (WHERE a.file_count > 1),
       count(DISTINCT a.applicant_id) FILTER (WHERE a.applies_elsewhere),
       count(DISTINCT a.applicant_id) FILTER (WHERE a.applies_elsewhere AND a.file_count > 1)
  FROM app a
 WHERE a.program_id IS NULL
HAVING count(a.id) > 0
ORDER BY program;
```

Result on the imported synthetic export (13 applications):

| program | applications | ready | not_ready | with_multiple_files | applicants_also_elsewhere | multi_file_applicants_also_elsewhere |
|---|---|---|---|---|---|---|
| (program not resolved) | 1 | 0 | 1 | 0 | 0 | 0 |
| Arizona State University | 2 | 1 | 1 | 1 | 1 | 1 |
| Boston University | 2 | 1 | 1 | 0 | 0 | 0 |
| University of Illinois Urbana-Champaign | 2 | 2 | 0 | 1 | 0 | 0 |
| University of Michigan - Ann Arbor | 2 | 1 | 1 | 0 | 0 | 0 |
| University of Washington - Seattle | 2 | 2 | 0 | 0 | 1 | 0 |
| University of Wisconsin - Madison | 2 | 2 | 0 | 0 | 0 | 0 |

Maya Sen (S-001) applies to both Arizona State and Washington. At Arizona State her application has two files, so she counts in both applicant columns there. At Washington it has one file, so she counts only in the broader column.

### 9.2 Per applicant

`status` is `all_ready` (every application ready), `some_ready`, `none_ready`, or `no_applications`.

```sql
-- Report 2: one row per applicant with their readiness status.
-- status: all_ready = every application is ready, some_ready = at least one, none_ready = none,
--         no_applications = the applicant has no application.
SELECT ap.student_ref,
       ap.full_name,
       ap.email,
       count(sa.id)                                                       AS applications,
       count(sa.id) FILTER (WHERE COALESCE(rr.is_ready, false))           AS ready_applications,
       CASE
           WHEN count(sa.id) = 0 THEN 'no_applications'
           WHEN count(sa.id) FILTER (WHERE COALESCE(rr.is_ready, false)) = count(sa.id) THEN 'all_ready'
           WHEN count(sa.id) FILTER (WHERE COALESCE(rr.is_ready, false)) > 0 THEN 'some_ready'
           ELSE 'none_ready'
       END                                                                AS status,
       string_agg(sa.legacy_case_ref || ' (' || COALESCE(p.name, 'program not resolved') || '): '
                  || CASE WHEN COALESCE(rr.is_ready, false) THEN 'ready' ELSE 'not ready' END,
                  '; ' ORDER BY sa.legacy_case_ref)                       AS detail
  FROM applicants ap
  LEFT JOIN student_applications sa ON sa.applicant_id = ap.id
  LEFT JOIN readiness_results rr   ON rr.application_id = sa.id
  LEFT JOIN programs p             ON p.id = sa.program_id
 GROUP BY ap.id, ap.student_ref, ap.full_name, ap.email
 ORDER BY ap.student_ref;
```

Result: 12 applicants. Eight are `all_ready`: S-001 to S-006, S-011 and S-012. Four are `none_ready`: S-007 (A-1008, missing file), S-008 (A-1009, ambiguous program), S-009 (A-1010, no email) and S-010 (A-1011, invalid date). Placing A-1006 on hold would move Maya (S-001) to `some_ready`.

## 10. Running the system

Three processes plus the database: the staff API (5181), the partner listener (5159), the React app (5173) and PostgreSQL (5433).

**Prerequisites:** .NET SDK 10, Docker, and **Node 22 LTS** (Node 20.19 or newer works; `web/package.json` enforces it). Copy `.env.example` to `.env` if you want to change the database defaults; the defaults work as they are.

```bash
# 1. Database (host port 5433, so it does not clash with a local Postgres on 5432)
docker compose up -d db

# 2. Create / update the schema (EF Core migrations; the app does not migrate on start)
dotnet tool restore
ASPNETCORE_ENVIRONMENT=Development dotnet ef database update --project src/Applystart.Web

# 3. Staff API on http://localhost:5181
ASPNETCORE_ENVIRONMENT=Development dotnet run --project src/Applystart.Web

# 4. Partner listener on http://localhost:5159 (a separate process, as in the brief)
dotnet run --project src/Applystart.Partner

# 5. Staff UI on http://localhost:5173 (proxies /api to the staff API)
cd web && npm install && npm run dev
```

Open http://localhost:5173. The browser only talks to the staff API; the API calls the partner listener, never the browser.

**Try the workflow end to end**
0. Open the app and enter any name on the development sign-in (the API does not check it yet).
1. **Applications** > **Import** (top right) > "Import the bundled export". Expect 13 imported, 2 merged, 1 rejected, 4 unresolved, and the list of what needs a person. Run it again: everything is unchanged. A banner on the Applications page reminds staff when the last import left records that need a person.
2. **Applications**: 9 Ready, 4 Not ready. The **Columns** menu shows or hides columns (the choice is remembered in the browser). Open A-1009 or A-1008 to see the readiness reasons; open A-1013 to see a Ready application with a "Hold" note.
3. On a Ready application, **Send to partner**. Use "Simulate partner behaviour" to see a rejection, a slow answer, a duplicate, and a timeout (no answer: status Unconfirmed, retry reuses the same request key). Each attempt appears in the history.
4. **Hold**: place A-1013 on hold and watch it become Not ready (R7), then remove the hold.
5. **Get assessment** on A-1002 (the two sponsor-letter notes disagree) or A-1001 (a transcript reported incomplete, then replaced). Without a Claude credential this is the labelled rule-based summary; see section 7.
6. **Programs**: sync deadlines from StudyQA (about 12 calls, 60 per hour allowed). **Report**: the same numbers as section 9.

**Shared front-end components (use these, do not rebuild them).** Anything that shows a list of records or the detail of one goes through two components in `web/src/components/`, so every screen behaves the same:
- `DataTable`: every list of records. Staff can show or hide columns (remembered in the browser per table), a column marked `enableHiding: false` is always shown, rows open a detail modal with `onRowClick`, and paging is optional and server-side (`pagination`). Define columns once with a stable `id` and a `header`; use `meta` for `align: 'right'`, `wrap`, `hideBelow` and `defaultHidden`. Never use a bare `<Table>` for a list.
- `DetailModal` (with `ModalSection`): the detail of any record. The header is fixed and only the body scrolls; loading and error states are built in. Open one through `useDetail()` (`openApplication`, `openProgram`) so it gets a linkable address and stacks correctly. Never add a detail page.

**Tests:** `dotnet test` (the database tests use a throwaway database on the same Postgres and skip themselves if it is not running). Front end: `cd web && npm run build` type-checks and builds; `npm run lint` runs oxlint.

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

*TBD.* Nothing has been spent on the Claude API so far. The assessment stores `input_tokens` and `output_tokens` on every Claude result, so the real figures will come from the `assessments` table once the live integration is run (see the status note in section 7).

## 15. To do

### Front end

**Done: Tailwind, shadcn/ui and a design system in separate CSS files.** The staff UI (`web/`) uses Tailwind CSS v4 and shadcn/ui components (Button, Card, Badge, Alert, Table, Tabs, Select, Input, Textarea, Label, Skeleton, Tooltip, Sonner toasts) with lucide icons. It has an app shell with a top bar, stat cards on the Applications page that double as filters, an alert-based readiness explanation, a notes timeline, skeleton loading states and toasts for results. The API wrapper in `src/api.ts` is unchanged.

The design system lives in `web/src/styles/`, one concern per file, and components use only semantic tokens (`bg-success-soft`, `text-danger-ink`, `border-advisory`), never colour values. A check that no hex value appears in any `.ts` or `.tsx` file passes.

```
web/src/styles/
  index.css        # imports the files below in order, plus Tailwind and the self-hosted fonts
  tokens.css       # the ONLY file with raw values: palette, status colours, fonts, radius, shadows
  theme.css        # semantic tokens (primary, destructive, success, warning, info, advisory) and the shadcn/Tailwind mapping
  base.css         # element defaults: body, headings, links, visible focus ring, reduced motion
  components.css   # shared patterns that are not a shadcn component: advisory frame, note timeline, anchor flash
```

Colours come from applystart.com's published stylesheet (read on 2026-12-11; re-check if the site changes). How they are used:

| Token | Value | Use here |
|---|---|---|
| brand coral | `#ff5a60` | **Accent only**: brand mark, active navigation underline, focus ring, selected filter card |
| coral dark | `#c42a33` | Links (5.6:1 on white) |
| slate | `#3b3e55` | Text, **primary buttons** (white on it is 10.5:1) |
| slate deep | `#2c2f42` | Top bar |
| page / card / border | `#f7f5f2` / `#ffffff` / `#e5e5e5` | Backgrounds and rules |
| success `#3eb75e`, warning `#ff8f3c`, danger `#ff0003`, info `#1ba2db` | | Solid colour for borders and icons only. Badges and alerts use a pale tint with dark text of the same hue |
| purple | `#8e56ff` | The advisory assessment panel (dashed frame), so it never looks like a readiness result |

Fonts are Ubuntu (headings) and Open Sans (body), self-hosted through `@fontsource`, with system fonts as the fallback.

Decisions that came from the brand colours:
- **Brand coral is not used for errors, and not for small text or primary buttons.** White on coral is only 3.05:1, white on the site's green 2.58:1 and on its orange 2.27:1, all below the 4.5:1 WCAG AA asks for. So primary buttons are slate, coral is an accent, and status badges are tinted with dark text. Every foreground and background pair actually used is 4.8:1 or better.
- Colour is never the only signal: every status has an icon and a word.
- The site's logo and images are not copied; only colour and type tokens are.

**Still to do:**

**UX problems found in the first review of the new UI** (these come first, because they undercut the point of the front end):

- [x] **Import page now shows who and what, not just a reference.** Each issue shows the student's name and email, the program and a link to the application when it exists. Records that were never imported (the rejected A-1012 row, orphan notes N-19 and N-22, the orphan file) show the spreadsheet's own data instead: the row as written, or the note text, author, time and the case it claimed to belong to. Issues are grouped as *Not imported*, *Imported but blocked*, *Not attached to any application* and, last and muted, *Duplicates merged automatically*, each with a one-line meaning and a plain-language next step. The sheet and row are kept as small secondary text, and the readiness-after-import table shows name and email too.
  How it works: for imported records the API looks the person up when asked (so a corrected name shows up later); for records that were not imported it stores the spreadsheet row as written in `import_issues.source` (jsonb) at import time, because the source file is not kept. Both the import response and the "latest run" endpoint use one builder, so what you see after a run and after a reload cannot differ. A run recorded before this change has no source detail, and the page says so until the import is run again.
- [x] **Importing lives on the Applications page, not on a page of its own.** The **Import** button (top right) opens a drawer with the bundled-export and upload buttons, the counts and the grouped "needs a person" list. A banner on the page says how many records the last import left for a person, with a Review button. The old `/import` address redirects to Applications.
- [x] **Common components extracted.** `DataTable` and `DetailModal` (see section 10) now back every table (Applications, Programs, both Report tables, the Import table) and both detail modals, so column visibility, paging, fixed modal headers and loading states are written once.
- [x] **One way to see detail: a modal.** Selecting any row or link that leads to an application or a program (in the Applications table, the Programs table, the program modal's application list, and the Import drawer) opens the same modal on top of the current page, so staff never lose their place, filters or scroll. The open modal is kept in the address (`?application=` / `?program=`), so it can be linked to and Back closes it, and a modal opened from another stacks on top (Esc closes the top one first). The old `/applications/{id}` address redirects to the modal. Changing something inside a modal (a hold, a send) refreshes the list behind it. The Report tables have no detail behind their rows, so they stay plain.
- [x] **Design pass on Applications and the application modal** (using the frontend-design skill; colours, fonts and shadcn unchanged). The application page now opens on a verdict band ("Ready to send" or "Not ready: 2 things to fix") with the reasons listed plainly inside it. Record and Notes are plain sections, only Send and Hold stay as cards, and Hold stays folded until asked for. The assessment shows a plain-language reason when Claude is not used, with the raw error under "Technical detail". The five big filter cards became a slim row of filter pills. Buttons were renamed to say what they do ("Refresh assessment", "Ask again anyway"), and dot-joined strings were replaced with sentences.
- [x] **The Programs page can be searched, paged and opened.** A search box (matches name, country or spelling, after a short pause in typing), a page-size choice and Previous/Next with "Showing 1–6 of 6". Selecting a program opens a modal with its deadline (date, days remaining, source and what that source means), why the date matters (rule R3), the spreadsheet spellings that map to it with ambiguous ones such as `uw` called out, and the applications to it with name, email, readiness and status.
- [x] **The applications table is configurable.** A **Columns** menu shows or hides Student, Email, Program, Readiness, Files and notes, and Status (Case is always shown so a row can always be opened), and remembers the choice in the browser. The email column was added, and the old "Partner" column is now **Status**. The table uses TanStack Table v8.
- [x] **Navigation is a sidebar.** A collapsible left sidebar (shadcn `Sidebar`) groups the sections (Work: Applications; Data: Programs, Report), highlights the current page with a coral mark, collapses to icons, becomes a drawer on narrow screens and can be toggled with the button or Ctrl/Cmd+B. The number of applications that are not ready shows next to Applications on every page. The sidebar colours are tokens in `theme.css`.
- [ ] **Check the other pages for the same fault**: anywhere the UI shows a reference (`A-xxxx`, `N-xx`, `S-xxx`) on its own, it should also show the person or text it refers to. Likely candidates are the readiness reasons, the submission history and the report's applicant detail.

- [x] **TanStack Router** replaces `react-router-dom`. Routing is **file-based**: each route is a file under `web/src/routes/` (`sign-in.tsx`, `_app.tsx` for the guarded layout, `_app/applications.tsx`, `_app/programs.tsx`, `_app/report.tsx`, plus two redirect files for the old `/applications/{id}` and `/import` addresses), and the TanStack Router Vite plugin generates `src/routeTree.gen.ts` from them. To add a page, add a file; do not edit the generated file (it is committed so a fresh checkout type-checks, and the plugin keeps it current while `npm run dev` runs). `src/main.tsx` creates the router from the generated tree. The `_app` layout guards every staff page. Every search param is typed and validated in `lib/search.ts`, and a malformed value is dropped instead of breaking the page. The root route owns `?application=` and `?program=` (the detail modals), so every page inherits them. Filters and search are in the address too: `/applications?filter=notready&q=nia`, `/programs?q=uw&size=5&page=2`, `/report?tab=applicants`, so any view can be linked to and Back and Forward step through them. The old `/applications/{id}` and `/import` addresses redirect. Search boxes go through one hook (`useSearchBox`) that updates the address after a short pause.
- [x] **TanStack Query** replaces `useLoad` (deleted). `lib/queries.ts` holds one key per resource (`applications`, `application(id)`, `assessment(id)`, `submissions(id)`, `programs`, `program(id)`, `report`, `import/latest`) and the mutations. Each mutation names what it makes stale: a hold refetches the application, the list, the assessment (so `isCurrent` flips on screen at once), the programs and the report; a send also refetches the submission history; an import refetches everything. There are no manual `reload` calls left. Submit, import, program sync and assessment are mutations with a pending state. Errors that are a 4xx are not retried.
- [x] **Zustand holds the session** (`stores/auth.ts`): the user and an optional token, and nothing from the server. The router guard sends anyone signed out to `/sign-in` and back to the page they wanted (a return address outside the app is ignored). The API wrapper sends `Authorization: Bearer <token>` when there is a token and signs the user out on any 401; signing out clears the query cache so the next person sees none of it. Only the user's name is kept, in `sessionStorage`; the token is never written to storage. The Hold form's initials start from the signed-in user, and the sidebar shows who is signed in with a Sign out button. **This is the front-end half only, and the sign-in page is a development stub**: it takes any name, the server checks nothing, and it says so on screen. Real sign-in is the next section.

### Authentication does not exist on the server yet

The front end now has a session store, a route guard and 401 handling (see above), but the staff API still has **no authentication at all**: anyone who can reach port 5181 can import, hold and send. That is acceptable only for a local exercise. Before the store is useful, decide and build:

- [ ] How staff sign in (for example ASP.NET Core Identity with cookies, or OIDC against the company's identity provider) and which endpoints require it. Everything under `/api` except `/health` should.
- [ ] Who did what: the hold form currently asks for initials as free text. With sign-in, `hold_set_by` and the submission record should come from the signed-in user, not from a text box.
- [ ] Roles, if needed (for example, only some staff may send to the partner).
- [ ] Keep tokens out of `localStorage` if possible (prefer an HTTP-only cookie), and never commit credentials.

### Smaller follow-ups

- [ ] Serve the built SPA from the staff API for release (`web/dist`), with unknown `/api/...` paths returning 404 rather than the SPA page. See section 11.
- [ ] A component or end-to-end test pass on the UI (it currently has type-checking and lint only).
- [ ] Run the live Claude assessment and record the real token counts and cost. See section 7 and section 14.
