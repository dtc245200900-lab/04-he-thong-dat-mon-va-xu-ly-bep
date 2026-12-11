(function () {
  "use strict";
  const state = { menu:[], category:"Tất cả", search:"", cart:new Map(), order:null, orders:[], hub:null, watched:new Set(), loading:false, retry:null };
  const $ = function (id) { return document.getElementById(id); };
  const money = new Intl.NumberFormat("vi-VN",{style:"currency",currency:"VND",maximumFractionDigits:0});
  const categoryNames = {"Mon nuoc":"Món nước","Com":"Cơm","Mon xao":"Món xào","Mon an them":"Món ăn thêm","Do uong":"Đồ uống"};
  const icons = {"Tất cả":"✦","Mon nuoc":"🍜","Com":"🍚","Mon xao":"🥘","Mon an them":"🥢","Do uong":"🧋"};
  const tones = {"Mon nuoc":"#e9efdf","Com":"#f4e9d8","Mon xao":"#e9eadd","Mon an them":"#f4e5dc","Do uong":"#e1ece9"};
  const statusNames = {Pending:"Đã nhận đơn",Preparing:"Bếp đang chuẩn bị",Ready:"Sẵn sàng",Cancelled:"Đã hủy"};

  function esc(value) {
    return String(value == null ? "" : value).replace(/[&<>"']/g,function (c) {
      return {"&":"&amp;","<":"&lt;",">":"&gt;","\"":"&quot;","'":"&#39;"}[c];
    });
  }
  function toast(message,isError) {
    const node=document.createElement("div");
    node.className="toast"+(isError?" error":"");
    node.textContent=message;
    $("toastRegion").appendChild(node);
    window.setTimeout(function(){node.remove();},3500);
  }
  function setConnection(mode,label) {
    const node=$("realtimeBadge");
    node.classList.remove("live","offline","connecting");
    node.classList.add(mode);
    $("realtimeLabel").textContent=label;
  }
  async function api(url,options) {
    const response=await fetch(url,Object.assign({headers:{"Accept":"application/json"}},options||{}));
    const text=await response.text();
    let data=null;
    if(text){try{data=JSON.parse(text);}catch(_){}}
    if(!response.ok) throw new Error((data&&data.message)||("Máy chủ trả mã "+response.status+"."));
    return data;
  }
  async function gql(query) {
    const response=await fetch("/graphql",{method:"POST",headers:{"Content-Type":"application/json","Accept":"application/json"},body:JSON.stringify({query:query})});
    const data=await response.json();
    if(!response.ok||(data.errors&&data.errors.length)) throw new Error(data.errors&&data.errors.length?data.errors.map(function(e){return e.message;}).join("; "):"Không tải được dữ liệu.");
    return data.data;
  }
  function categoryName(value){return categoryNames[value]||value||"Khác";}
  function cartRows(){return Array.from(state.cart.values());}

  function renderCategories(){
    const all=["Tất cả"].concat(Array.from(new Set(state.menu.map(function(x){return x.category;}))));
    $("categoryList").innerHTML=all.map(function(c){
      return '<button type="button" class="'+(state.category===c?"active":"")+'" data-category="'+esc(c)+'"><span class="category-symbol">'+(icons[c]||"🍽️")+'</span>'+esc(categoryName(c))+'</button>';
    }).join("");
  }
  function renderMenu(){
    const term=state.search.trim().toLocaleLowerCase("vi");
    const rows=state.menu.filter(function(x){
      return (state.category==="Tất cả"||x.category===state.category)&&(!term||(x.name+" "+x.description+" "+categoryName(x.category)).toLocaleLowerCase("vi").includes(term));
    });
    $("menuCount").textContent=rows.length+" món đang hiển thị";
    $("menuGrid").innerHTML=rows.length?rows.map(function(x){
      const selected=state.cart.get(x.id);
      return '<article class="food-card"><div class="food-art" style="--tone:'+(tones[x.category]||"#edf0df")+'"><span class="food-tag">'+esc(categoryName(x.category))+'</span>'+(icons[x.category]||"🍽️")+'</div>'+
        '<div class="food-info"><h3 title="'+esc(x.name)+'">'+esc(x.name)+'</h3><p>'+esc(x.description)+'</p><div class="food-bottom"><span class="price">'+money.format(x.price)+'</span>'+
        '<button class="add'+(selected?" selected":"")+'" data-add="'+x.id+'" type="button">'+(selected?"✓ "+selected.quantity:"+ Thêm")+'</button></div></div></article>';
    }).join(""):'<div class="message">Không tìm thấy món phù hợp. Thử từ khóa khác nhé.</div>';
  }
  function renderCart(){
    const rows=cartRows();
    const quantity=rows.reduce(function(s,x){return s+x.quantity;},0);
    const total=rows.reduce(function(s,x){return s+x.item.price*x.quantity;},0);
    $("cartCount").textContent=quantity;
    $("cartTotal").textContent=money.format(total);
    $("placeOrder").disabled=!rows.length;
    $("cartItems").innerHTML=rows.length?rows.map(function(x){
      return '<div class="cart-row"><i>'+(icons[x.item.category]||"🍽️")+'</i><div><strong>'+esc(x.item.name)+'</strong><small>'+money.format(x.item.price*x.quantity)+'</small></div>'+
        '<div class="qty"><button type="button" data-cart="'+x.item.id+'" data-delta="-1">−</button><b>'+x.quantity+'</b><button type="button" data-cart="'+x.item.id+'" data-delta="1">+</button></div></div>';
    }).join(""):'<div class="empty">🥣<br><br>Giỏ món còn trống<br>Chọn món ngon để bắt đầu.</div>';
  }
  function changeCart(id,delta){
    const item=state.menu.find(function(x){return x.id===id;});
    if(!item)return;
    const old=state.cart.get(id), count=(old?old.quantity:0)+delta;
    if(count<=0)state.cart.delete(id);else state.cart.set(id,{item:item,quantity:Math.min(count,99)});
    renderCart();renderMenu();
  }

  function renderTracking(){
    const order=state.order;
    $("trackingPanel").hidden=!order;
    if(!order)return;
    $("orderNumber").textContent="#"+order.id;
    const status=order.status||"Pending", stages=["Pending","Preparing","Ready"], current=stages.indexOf(status);
    const progress=status==="Ready"?"82%":status==="Preparing"?"41%":"0%";
    const timeline=status==="Cancelled"?'<div class="cancel-msg">Đơn hàng đã được hủy.</div>':
      '<div class="timeline" style="--progress:'+progress+'">'+stages.map(function(step,index){
        return '<div class="step'+(index<current?" done":index===current?" current":"")+'"><i>'+(index<current?"✓":index+1)+'</i><span>'+esc(statusNames[step])+'</span></div>';
      }).join("")+'</div>';
    const items=(order.items||[]).map(function(item){return '<div class="track-row"><span>'+esc(item.menuItemName)+' × '+item.quantity+'</span><strong>'+money.format(item.lineTotal)+'</strong></div>';}).join("");
    const canCancel=status==="Pending"||status==="Preparing";
    $("trackingContent").innerHTML='<div class="tracking-card"><div><div class="statusline"><span class="pill '+status+'">'+esc(statusNames[status]||status)+'</span><small>'+
      (order.createdAt?new Date(order.createdAt).toLocaleTimeString("vi-VN",{hour:"2-digit",minute:"2-digit"}):"")+'</small></div>'+timeline+
      (canCancel?'<button id="cancelOrder" class="cancel-order" type="button">Hủy đơn hàng</button>':'')+'</div><div class="track-items">'+
      '<div class="track-row"><span>Người nhận</span><strong>'+esc(order.customerName)+'</strong></div>'+items+
      '<div class="track-row track-total"><span>Tổng cộng</span><strong>'+money.format(order.totalAmount)+'</strong></div></div></div>';
  }
  function wantedOrders(){
    const ids=new Set();
    if(state.order&&["Pending","Preparing"].includes(state.order.status))ids.add(Number(state.order.id));
    state.orders.forEach(function(o){if(["Pending","Preparing"].includes(o.status))ids.add(Number(o.id));});
    return ids;
  }
  async function syncHub(){
    if(!state.hub||!window.signalR||state.hub.state!==signalR.HubConnectionState.Connected)return;
    const wanted=wantedOrders();
    for(const id of Array.from(state.watched)){
      if(!wanted.has(id)){try{await state.hub.invoke("UnwatchOrder",id);}catch(_){}state.watched.delete(id);}
    }
    for(const id of Array.from(wanted)){
      if(!state.watched.has(id)){try{await state.hub.invoke("WatchOrder",id);state.watched.add(id);}catch(e){console.warn(e);}}
    }
  }
  async function followOrder(order){
    state.order=order;
    try{localStorage.setItem("lastRestaurantOrderId",String(order.id));}catch(_){}
    renderTracking();await syncHub();
    try{state.order=await api("/orders/"+encodeURIComponent(order.id));renderTracking();await syncHub();}catch(_){}
  }
  function statusChanged(message){
    const id=Number(message.orderId);
    if(state.order&&Number(state.order.id)===id){state.order.status=message.newStatus;renderTracking();}
    const row=state.orders.find(function(o){return Number(o.id)===id;});
    if(row)row.status=message.newStatus;
    renderBoard();toast("Đơn #"+id+" · "+(statusNames[message.newStatus]||message.newStatus));
    syncHub();refreshKitchen();
  }
  function connectHub(){
    if(!window.signalR){setConnection("offline","Đang đồng bộ dự phòng");return;}
    if(!state.hub){
      const base=document.body.dataset.notificationBase||"http://localhost:5270";
      state.hub=new signalR.HubConnectionBuilder().withUrl(base+"/hubs/orders").withAutomaticReconnect().configureLogging(signalR.LogLevel.Error).build();
      state.hub.on("OrderStatusChanged",statusChanged);
      state.hub.onreconnecting(function(){setConnection("connecting","Đang kết nối lại");});
      state.hub.onreconnected(function(){setConnection("live","SignalR đang hoạt động");state.watched.clear();syncHub();refreshKitchen();});
      state.hub.onclose(function(){setConnection("offline","Đang đồng bộ dự phòng");if(state.retry)clearTimeout(state.retry);state.retry=setTimeout(connectHub,5000);});
    }
    if(state.hub.state!==signalR.HubConnectionState.Disconnected)return;
    state.hub.start().then(function(){setConnection("live","SignalR đang hoạt động");syncHub();}).catch(function(error){
      console.warn("SignalR chưa kết nối:",error);setConnection("offline","Đang đồng bộ dự phòng");
      if(state.retry)clearTimeout(state.retry);state.retry=setTimeout(connectHub,5000);
    });
  }

  function orderCard(order){
    const lines=(order.items||[]).map(function(item){return '<div class="order-line"><span>'+esc(item.menuItemName)+'</span><span>× '+item.quantity+'</span></div>';}).join("");
    const time=order.createdAt?new Date(order.createdAt).toLocaleTimeString("vi-VN",{hour:"2-digit",minute:"2-digit"}):"";
    return '<article class="order-card"><header><strong>#'+esc(order.id)+'</strong><time>'+esc(time)+'</time></header><p>'+esc(order.customerName)+'</p><div class="order-lines">'+
      (lines||'<small>Chưa có chi tiết món</small>')+'</div><div class="order-sum"><span>Tổng đơn</span><span>'+money.format(order.totalAmount)+'</span></div></article>';
  }
  function renderBoard(){
    const map={Pending:["pendingLane","pendingLaneCount","pendingCount"],Preparing:["preparingLane","preparingLaneCount","preparingCount"],Ready:["readyLane","readyLaneCount","readyCount"],Cancelled:["cancelledLane","cancelledLaneCount","cancelledCount"]};
    Object.keys(map).forEach(function(status){
      const rows=state.orders.filter(function(o){return o.status===status;}),ids=map[status];
      $(ids[1]).textContent=rows.length;$(ids[2]).textContent=rows.length;
      $(ids[0]).innerHTML=rows.length?rows.map(orderCard).join(""):'<div class="empty-lane">Chưa có đơn</div>';
    });
  }
  async function refreshKitchen(){
    if(state.loading)return;
    state.loading=true;$("kitchenMessage").hidden=true;
    try{
      const data=await gql("query KitchenDashboard { orders { id customerName status totalAmount createdAt items { menuItemName quantity lineTotal } } }");
      state.orders=(data.orders||[]).sort(function(a,b){return Number(b.id)-Number(a.id);});
      renderBoard();await syncHub();
    }catch(error){$("kitchenMessage").textContent="Không tải được bảng bếp: "+error.message;$("kitchenMessage").hidden=false;}
    finally{state.loading=false;}
  }
  async function restoreOrder(){
    let id=null;try{id=localStorage.getItem("lastRestaurantOrderId");}catch(_){}
    if(!id)return;
    try{state.order=await api("/orders/"+encodeURIComponent(id));renderTracking();await syncHub();}
    catch(_){try{localStorage.removeItem("lastRestaurantOrderId");}catch(__){}}
  }
  async function refreshOrder(){
    if(!state.order)return;
    try{state.order=await api("/orders/"+encodeURIComponent(state.order.id));renderTracking();await syncHub();}catch(_){}
  }
  async function loadMenu(){
    try{state.menu=await api("/menu")||[];renderCategories();renderMenu();renderCart();}
    catch(error){$("menuMessage").textContent="Không tải được thực đơn: "+error.message;$("menuMessage").hidden=false;$("menuCount").textContent="Chưa kết nối được Order API";}
  }
  async function submitOrder(event){
    event.preventDefault();
    const name=$("customerName").value.trim();
    const items=cartRows().map(function(x){return{menuItemId:x.item.id,quantity:x.quantity};});
    if(!name||!items.length){toast("Nhập tên và chọn ít nhất một món nhé.",true);return;}
    const button=$("placeOrder");button.disabled=true;button.querySelector("span").textContent="Đang gửi đơn...";
    try{
      const order=await api("/orders",{method:"POST",headers:{"Content-Type":"application/json","Accept":"application/json"},body:JSON.stringify({customerName:name,items:items})});
      state.cart.clear();renderCart();renderMenu();await followOrder(order);toast("Đã gửi đơn #"+order.id+" đến bếp.");
      $("trackingPanel").scrollIntoView({behavior:"smooth",block:"center"});refreshKitchen();
    }catch(error){toast(error.message||"Chưa gửi được đơn.",true);}
    finally{button.querySelector("span").textContent="Gửi đơn đến bếp";button.disabled=state.cart.size===0;}
  }
  async function cancelOrder(){
    if(!state.order)return;
    try{state.order=await api("/orders/"+encodeURIComponent(state.order.id)+"/cancel",{method:"POST"});renderTracking();await syncHub();await refreshKitchen();toast("Đơn #"+state.order.id+" đã được hủy.");}
    catch(error){toast(error.message||"Không hủy được đơn.",true);}
  }
  function showPage(id){
    document.querySelectorAll(".page").forEach(function(p){p.hidden=p.id!==id;});
    document.querySelectorAll(".nav-button").forEach(function(b){b.classList.toggle("active",b.dataset.page===id);});
    if(id==="kitchenPage")refreshKitchen();window.scrollTo({top:0,behavior:"smooth"});
  }

  document.querySelectorAll(".nav-button").forEach(function(b){b.addEventListener("click",function(){showPage(b.dataset.page);});});
  $("menuSearch").addEventListener("input",function(e){state.search=e.target.value;renderMenu();});
  $("categoryList").addEventListener("click",function(e){const b=e.target.closest("[data-category]");if(b){state.category=b.dataset.category;renderCategories();renderMenu();}});
  $("menuGrid").addEventListener("click",function(e){const b=e.target.closest("[data-add]");if(b)changeCart(Number(b.dataset.add),1);});
  $("cartItems").addEventListener("click",function(e){const b=e.target.closest("[data-cart]");if(b)changeCart(Number(b.dataset.cart),Number(b.dataset.delta));});
  $("checkoutForm").addEventListener("submit",submitOrder);
  $("trackingContent").addEventListener("click",function(e){if(e.target.closest("#cancelOrder"))cancelOrder();});
  $("hideTracking").addEventListener("click",function(){$("trackingPanel").hidden=true;});
  $("refreshKitchen").addEventListener("click",refreshKitchen);
  loadMenu();restoreOrder();connectHub();refreshKitchen();
  window.setInterval(refreshKitchen,5000);
  window.setInterval(function(){if(!window.signalR||!state.hub||state.hub.state!==signalR.HubConnectionState.Connected)refreshOrder();},4000);
})();