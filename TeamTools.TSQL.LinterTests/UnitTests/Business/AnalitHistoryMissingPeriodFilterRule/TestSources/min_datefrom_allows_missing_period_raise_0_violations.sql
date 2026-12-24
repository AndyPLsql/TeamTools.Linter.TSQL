SELECT MIN(ah.DateFrom) AS FirstDateFrom
FROM dbo.AnalitHistory AS ah
WHERE ah.IDAnalitType = @IDAnalitType
  AND ah.IDAnalitColumns = @IDAnalitColumns
  AND ah.IDAnalit = @IDAnalit
  AND ah.IDFirm = @IDFirm
  AND ah.IDStructs = @IDStructs;
