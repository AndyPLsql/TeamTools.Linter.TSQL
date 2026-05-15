select *
from #sometable as st
inner join dbo.Analit as a123
    on a123.IDAnalit = st.IDAnalit
where st.IDAnalitType = 44;
