SELECT ah.IDAnalit
FROM dbo.AnalitHistory ah
WHERE ah.DateFrom <= @Date;
