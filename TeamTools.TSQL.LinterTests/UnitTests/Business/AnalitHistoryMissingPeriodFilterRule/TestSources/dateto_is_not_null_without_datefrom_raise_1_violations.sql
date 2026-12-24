SELECT ah.IDAnalit
FROM dbo.AnalitHistory AS ah
WHERE ah.DateTo IS NOT NULL;
