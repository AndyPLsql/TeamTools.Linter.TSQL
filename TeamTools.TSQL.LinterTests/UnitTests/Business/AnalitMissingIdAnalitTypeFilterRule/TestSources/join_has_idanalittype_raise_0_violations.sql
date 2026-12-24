select *
from #sometable as st
inner join dbo.Analit as a
    on a.IDAnalit = st.IDAnalit
   and a.IDAnalitType = st.IDAnalitType;
