SELECT D.IDDoc
FROM t_DocReestr D
LEFT JOIN AnalitHistory ah5
    ON ah5.IDAnalit = D.IDFirm
   AND ah5.IDAnalitColumns = 5
   AND D.Data01 BETWEEN ah5.DateFrom AND COALESCE(ah5.DateTo, DATEADD(day, 1, D.Data01));
