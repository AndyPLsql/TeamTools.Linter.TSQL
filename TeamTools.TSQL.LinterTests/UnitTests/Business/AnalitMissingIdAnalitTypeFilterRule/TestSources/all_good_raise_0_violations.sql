select *
from dbo.Analit as a
where a.IDAnalitType = 12;

SELECT	@IDFirmAcc = IDAnalit,
	@IDFirmBank = Int02
FROM	Analit(NOLOCK)
WHERE	IDAnalitType = @IDAnaTypeAcc
AND	Text01 = @FirmAcc
AND	IDFirm IN (0, @IDFirm)
AND	IDStructs IN (0, @IDStructs);

select 
		IDAnalit			IDAnalit 
	, Int23				Int23	
into #a111
from [dbo].[Analit] a111 with (nolock)
where IDAnalitType = 111
	and IDStructs = @IDStructs
	and IDFirm = @IDFirm
	and isnull(Int23,0)<>0;
