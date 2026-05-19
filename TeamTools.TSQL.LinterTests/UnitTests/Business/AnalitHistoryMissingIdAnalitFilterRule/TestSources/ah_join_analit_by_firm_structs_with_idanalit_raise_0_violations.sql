SELECT ah.IDAnalit
FROM dbo.AnalitHistory ah
JOIN dbo.Analit a
    ON ah.IDFirm = a.IDFirm
   AND ah.IDStructs = a.IDStructs
   AND ah.IDAnalit = a.IDAnalit;
