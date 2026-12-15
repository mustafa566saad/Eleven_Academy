-- Read only. Run against the intended database before AddAdmissionsAndPromotions.
-- Any result needs a human decision before deployment. Never consolidate historical records.
WITH existing AS
(
    SELECT Id, Code, UPPER(LTRIM(RTRIM(Code))) AS normalized, UsageCount
    FROM dbo.Discounts WHERE IsDeleted = 0 AND Code IS NOT NULL
),
checked AS
(
    SELECT *, COUNT_BIG(*) OVER (PARTITION BY normalized) AS occurrences
    FROM existing
)
SELECT Id, Code, normalized, UsageCount, occurrences
FROM checked
WHERE occurrences > 1 OR normalized = '' OR Code LIKE '%' + CHAR(9) + '%'
   OR Code LIKE '%' + CHAR(13) + '%' OR Code LIKE '%' + CHAR(10) + '%'
ORDER BY normalized, Id;
