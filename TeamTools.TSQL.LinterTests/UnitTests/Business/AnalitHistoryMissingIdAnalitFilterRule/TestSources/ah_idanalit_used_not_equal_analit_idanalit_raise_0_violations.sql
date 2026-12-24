SELECT ah185.IDAnalit
FROM dbo.R r
LEFT JOIN dbo.Analit a111 ON
    a111.IDAnalit = r.ID111
    AND a111.IDAnalitType = 111
    AND a111.IDFirm = r.IDFirm
    AND a111.IDStructs = r.IDStructs
LEFT JOIN dbo.AnalitHistory ah185 ON
    ah185.IDAnalitType = 111
    AND ah185.IDAnalit = r.ID111
    AND ah185.IDFirm = a111.IDFirm
    AND ah185.IDStructs = a111.IDStructs
    AND ah185.IDAnalitColumns = 185;
