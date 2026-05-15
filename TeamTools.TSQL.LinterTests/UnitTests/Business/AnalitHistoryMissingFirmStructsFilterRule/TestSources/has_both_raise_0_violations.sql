SELECT ah.IDAnalit
FROM dbo.AnalitHistory ah
WHERE ah.IDFirm = @IDFirm
  AND ah.IDStructs = @IDStructs;
