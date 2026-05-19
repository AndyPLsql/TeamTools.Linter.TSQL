SELECT 1
FROM dbo.t_DocReestr tdr
LEFT JOIN dbo.Analit a112 ON
    a112.IDAnalitType = 112
    AND a112.IDFirm = tdr.IDFirm
    AND a112.IDStructs = tdr.IDStructs
    AND a112.Int01 = tdr.Analit01
LEFT JOIN dbo.AnalitHistory ah3225 ON
    ah3225.IDAnalitType = 112
    AND ah3225.IDAnalitColumns = 3225
    AND ah3225.IDAnalit = a112.IDAnalit
    AND ah3225.IDFirm = tdr.IDFirm
    AND ah3225.IDStructs = tdr.IDStructs
    AND ah3225.DateFrom <= @Date
    AND ISNULL(ah3225.DateTo, DATEADD(dd, 1, @Date)) > @Date;
