SELECT ah.IDAnalit
FROM dbo.AnalitHistory AS ah
WHERE ah.DateTo >= @Date
  OR ah.DateTo IS NULL;
