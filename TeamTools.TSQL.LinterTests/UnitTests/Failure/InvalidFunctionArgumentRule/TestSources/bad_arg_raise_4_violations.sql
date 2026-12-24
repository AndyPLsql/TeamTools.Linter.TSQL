DECLARE @foo NCHAR(10)

SELECT FORMAT(@foo, 'c') -- format does not support strings

SET @bar = DATEPART(@foo, @dt) -- bad datepart

SELECT SUBSTRING('ABCDEF', 1, -3) -- bad length

SELECT EOMONTH('9999-12-01', 1) -- month_to_add overflows valid date range
