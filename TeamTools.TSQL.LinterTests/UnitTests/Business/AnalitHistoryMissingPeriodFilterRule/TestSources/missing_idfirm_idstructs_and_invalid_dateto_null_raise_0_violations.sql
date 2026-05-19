SELECT ah.IDAnalit
FROM dbo.AnalitHistory AS ah
WHERE ah.IDAnalitType = @IDAnalitType
  AND ah.IDAnalitColumns = @IDAnalitColumns
  AND ah.IDAnalit = @IDAnalit
  AND ah.DateFrom <= @Date
  AND (ah.DateTo >= @Date OR ah.DateTo = NULL);
