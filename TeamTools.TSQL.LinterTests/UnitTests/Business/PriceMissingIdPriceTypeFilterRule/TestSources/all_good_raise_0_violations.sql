select *
from dbo.t_Price as p
where p.IDPriceType = 12;

SELECT @IDPrice = IDPrice
FROM t_Price(NOLOCK)
WHERE IDPriceType = @IDPriceType
  AND PriceValue > 0;

select *
from #sometable as st
inner join dbo.t_Price as p
    on p.IDPrice = st.IDPrice
   and p.IDPriceType = st.IDPriceType;
