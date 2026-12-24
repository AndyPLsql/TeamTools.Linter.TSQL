SELECT FORMAT(@var, 'C', 'en-us', 2, 3) -- 1

SET @bar = DATEPART(DAY, @dt, 1, MONTH, 3) -- 2

SELECT EOMONTH(@dt, 1, 2) -- 3

SELECT CHARINDEX('A', 'ABC', 1, 2) -- 4

SELECT SUBSTRING('ABCDEF', 1, 2, 3) -- 5
