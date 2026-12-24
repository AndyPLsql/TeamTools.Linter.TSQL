select *
from #sometable as st
inner join dbo.t_Price as p
    on p.IDPrice = st.IDPrice
where st.IDPriceType = 44;
