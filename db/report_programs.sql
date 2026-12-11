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
