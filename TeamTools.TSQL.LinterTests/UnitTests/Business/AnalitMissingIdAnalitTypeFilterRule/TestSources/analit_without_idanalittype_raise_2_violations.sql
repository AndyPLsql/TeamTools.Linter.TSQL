select *
from Analit as a
where a.IDAnalit = 100;

select @ValSCHA = isnull(Int01, d.DefaultValue)
from 
	dbo.Analit with(nolock)
cross apply (
			select DefaultValue 
			from AnalitColumns with(nolock)
			where 
				IDAnalitType = 111
			and Alias = 'ВалютаСЧА'
			) as d
where
	IDAnalitType = 111
and IDAnalit = @IDContract
and IDFirm = @IDFirm
and IDStructs = @IDStructs;
