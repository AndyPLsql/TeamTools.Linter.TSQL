SELECT ah.IDAnalit
FROM dbo.AnalitHistory ah
JOIN dbo.Analit a
    ON ah.IDAnalitType = a.IDAnalitType;
