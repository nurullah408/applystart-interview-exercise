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
