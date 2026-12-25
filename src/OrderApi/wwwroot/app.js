(function () {
  "use strict";
  const state = { menu:[], category:"Tất cả", search:"", cart:new Map(), order:null, orders:[], hub:null, watched:new Set(), loading:false, retry:null };
  const $ = function (id) { return document.getElementById(id); };
  const money = new Intl.NumberFormat("vi-VN",{style:"currency",currency:"VND",maximumFractionDigits:0});
  const categoryNames = {"Mon nuoc":"Món nước","Com":"Cơm","Mon xao":"Món xào","Mon an them":"Món ăn thêm","Do uong":"Đồ uống","Banh mi":"Bánh mì"};
  const icons = {"Tất cả":"✦","Mon nuoc":"🍜","Com":"🍚","Mon xao":"🥘","Mon an them":"🥢","Do uong":"🧋","Banh mi":"🥖"};
  const tones = {"Mon nuoc":"#e9efdf","Com":"#f4e9d8","Mon xao":"#e9eadd","Mon an them":"#f4e5dc","Do uong":"#e1ece9"};
  const menuPresentation = {
    1:{name:"Phở bò",description:"Thịt bò mềm, bánh phở và nước dùng hầm xương.",image:"01-pho-bo.jpg"},
    2:{name:"Phở gà",description:"Thịt gà xé, bánh phở và nước dùng thanh nhẹ.",image:"02-pho-ga.jpg"},
    3:{name:"Bún bò Huế",description:"Bún sợi lớn, bò mềm và nước dùng đậm vị sả.",image:"03-bun-bo-hue.jpg"},
    4:{name:"Bún riêu cua",description:"Riêu cua, cà chua và đậu hũ trong nước dùng.",image:"04-bun-rieu.jpg"},
    5:{name:"Mì Quảng",description:"Mì vàng, tôm thịt, rau thơm và bánh tráng.",image:"05-mi-quang.jpg"},
    6:{name:"Hủ tiếu Nam Vang",description:"Hủ tiếu tôm thịt, trứng cút và nước dùng trong.",image:"06-hu-tieu.jpg"},
    7:{name:"Cơm tấm sườn",description:"Sườn nướng, cơm tấm, trứng ốp la và đồ chua.",image:"07-com-tam.jpg"},
    8:{name:"Cơm gà xối mỡ",description:"Gà chiên giòn ăn cùng cơm nóng và dưa leo.",image:"08-com-ga.jpg"},
    9:{name:"Cơm rang dưa bò",description:"Cơm rang tơi, thịt bò và dưa cải chua.",image:"09-com-rang-dua-bo.jpg"},
    10:{name:"Cơm chiên hải sản",description:"Cơm chiên nóng với tôm, mực và trứng.",image:"10-com-chien-hai-san.jpg"},
    11:{name:"Cơm thịt kho",description:"Thịt kho trứng mềm, ăn cùng cơm trắng.",image:"11-com-thit-kho.jpg"},
    12:{name:"Cơm bò lúc lắc",description:"Bò áp chảo, rau củ và cơm nóng.",image:"12-com-bo-luc-lac.jpg"},
    13:{name:"Mì xào bò",description:"Mì xào bò mềm cùng cải xanh và hành lá.",image:"13-mi-xao-bo.jpg"},
    14:{name:"Mì xào hải sản",description:"Mì trứng xào tôm mực và rau xanh.",image:"14-mi-xao-hai-san.jpg"},
    15:{name:"Miến xào cua",description:"Miến trong xào cùng thịt cua và hành lá.",image:"15-mien-xao-cua.jpg"},
    16:{name:"Nui xào bò",description:"Nui xào bò, trứng và cà chua.",image:"16-nui-xao-bo.jpg"},
    17:{name:"Rau muống xào tỏi",description:"Rau muống xanh giòn, xào thơm tỏi.",image:"17-rau-muong.jpg"},
    18:{name:"Bò xào lúc lắc",description:"Bò xào hành tây, ớt chuông và tiêu.",image:"18-bo-xao-luc-lac.jpg"},
    19:{name:"Chả giò",description:"Cuốn vàng giòn, dùng kèm rau và nước chấm.",image:"19-cha-gio.jpg"},
    20:{name:"Gỏi cuốn",description:"Tôm thịt, bún và rau cuốn bánh tráng.",image:"20-goi-cuon.jpg"},
    21:{name:"Cánh gà chiên nước mắm",description:"Cánh gà chiên giòn áo sốt nước mắm.",image:"21-canh-ga.jpg"},
    22:{name:"Khoai tây chiên",description:"Khoai tây vàng giòn, dùng kèm tương.",image:"22-khoai-tay.jpg"},
    23:{name:"Trứng chiên",description:"Trứng gà chiên vàng, thơm hành lá.",image:"23-trung-chien.jpg"},
    24:{name:"Đậu hũ chiên",description:"Đậu hũ chiên vàng, ngoài giòn trong mềm.",image:"24-dau-hu.jpg"},
    25:{name:"Coca-Cola",description:"Nước ngọt ướp lạnh, dùng kèm đá.",image:"25-coca-cola.jpg"},
    26:{name:"Trà đào",description:"Trà đào mát lạnh với lát đào.",image:"26-tra-dao.jpg"},
    27:{name:"Trà chanh",description:"Trà chanh tươi mát, dùng kèm đá.",image:"27-tra-chanh.jpg"},
    28:{name:"Cà phê sữa",description:"Cà phê đậm vị pha cùng sữa, dùng với đá.",image:"28-ca-phe-sua.jpg"},
    29:{name:"Nước cam",description:"Nước cam ép tươi, uống mát lạnh.",image:"29-nuoc-cam.jpg"},
    30:{name:"Nước suối",description:"Nước uống đóng chai, dùng lạnh.",image:"30-nuoc-suoi.jpg"},
    31:{name:"Bánh mì thịt nướng",description:"Bánh mì giòn kẹp thịt nướng và rau thơm.",image:"31-banh-mi.jpg"}
  };
  function searchable(value){return String(value||"").normalize("NFD").replace(/[\u0300-\u036f]/g,"").replace(/[đĐ]/g,"d").toLocaleLowerCase("vi");}
  function presentationFor(item){
    if(item&&menuPresentation[item.id])return menuPresentation[item.id];
    const raw=String(item&&(item.menuItemName||item.name)||"").normalize("NFD").replace(/[\u0300-\u036f]/g,"").replace(/[đĐ]/g,"d").toLocaleLowerCase("vi");
    for(const id of Object.keys(menuPresentation)){
      const view=menuPresentation[id],original=(state.menu.find(function(x){return Number(x.id)===Number(id);})||{}).name||"";
      const normalized=String(original).normalize("NFD").replace(/[\u0300-\u036f]/g,"").replace(/[đĐ]/g,"d").toLocaleLowerCase("vi");
      if(raw&&raw===normalized)return view;
    }
    return {name:String(item&&(item.menuItemName||item.name)||"Món ăn"),description:String(item&&item.description||""),image:""};
  }
  function foodImage(view){return view.image?"/images/foods/"+view.image:"/images/foods/01-pho-bo.jpg";}
  const statusNames = {Processing:"Đã nhận, chờ bếp",Pending:"Đã nhận đơn",Preparing:"Bếp đang chuẩn bị",Ready:"Sẵn sàng",Cancelled:"Đã hủy"};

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
    if(!response.ok){
      const error=new Error((data&&data.message)||("Máy chủ trả mã "+response.status+"."));
      error.status=response.status;
      error.code=data&&data.code?data.code:null;
      throw error;
    }
    return data;
  }
  function errorText(error){
    const labels=[];
    if(error&&error.status)labels.push("HTTP "+error.status);
    if(error&&error.code)labels.push(error.code);
    return (labels.length?labels.join(" · ")+": ":"")+(error&&error.message?error.message:"Đã xảy ra lỗi.");
  }  async function gql(query) {
    const response=await fetch("/graphql",{method:"POST",headers:{"Content-Type":"application/json","Accept":"application/json"},body:JSON.stringify({query:query})});
    const data=await response.json();
    if(!response.ok||(data.errors&&data.errors.length)) throw new Error(data.errors&&data.errors.length?data.errors.map(function(e){return e.message;}).join("; "):"Không tải được dữ liệu.");
    return data.data;
  }
  function categoryName(value){return categoryNames[value]||value||"Khác";}
  function menuCategory(item){return item&&Number(item.id)===31?"Banh mi":(item&&item.category)||"Khác";}
  function cartRows(){return Array.from(state.cart.values());}
  function estimateFields(order){
    if(!order||order.estimatedPreparationMinutes==null)return {};
    return {estimatedPreparationMinutes:order.estimatedPreparationMinutes,kitchenNote:order.kitchenNote||"",kitchenService:order.kitchenService||""};
  }
  function mergeEstimate(order,source){return Object.assign({},order,estimateFields(source));}
  function saveEstimate(order){
    try{
      if(order&&order.estimatedPreparationMinutes!=null){
        localStorage.setItem("lastRestaurantOrderEstimate",JSON.stringify(Object.assign({id:order.id},estimateFields(order))));
      }else localStorage.removeItem("lastRestaurantOrderEstimate");
    }catch(_){}
  }
  function readEstimate(orderId){
    try{
      const value=JSON.parse(localStorage.getItem("lastRestaurantOrderEstimate")||"null");
      return value&&Number(value.id)===Number(orderId)?value:null;
    }catch(_){return null;}
  }

  function renderCategories(){
    const all=["Tất cả"].concat(Array.from(new Set(state.menu.map(function(x){return menuCategory(x);}))));
    $("categoryList").innerHTML=all.map(function(c){
      return '<button type="button" class="'+(state.category===c?"active":"")+'" data-category="'+esc(c)+'"><span class="category-symbol">'+(icons[c]||"🍽️")+'</span>'+esc(categoryName(c))+'</button>';
    }).join("");
  }
  function renderMenu(){
    const term=searchable(state.search.trim());
    const rows=state.menu.filter(function(x){
      const view=presentationFor(x);
      return (state.category==="Tất cả"||menuCategory(x)===state.category)&&(!term||searchable(view.name+" "+view.description+" "+categoryName(menuCategory(x))).includes(term));
    });
    $("menuCount").textContent=rows.length+" món đang hiển thị";
    $("menuGrid").innerHTML=rows.length?rows.map(function(x){
      const selected=state.cart.get(x.id),view=presentationFor(x);
      return '<article class="food-card"><div class="food-art"><img class="food-photo" src="'+foodImage(view)+'" alt="'+esc(view.name)+'" loading="lazy" decoding="async"><span class="food-tag">'+esc(categoryName(menuCategory(x)))+'</span></div>'+
        '<div class="food-info"><h3 title="'+esc(view.name)+'">'+esc(view.name)+'</h3><p>'+esc(view.description)+'</p><div class="food-bottom"><span class="price">'+money.format(x.price)+'</span>'+
        '<button class="add'+(selected?" selected":"")+'" data-add="'+x.id+'" type="button" aria-label="Thêm '+esc(view.name)+' vào giỏ">'+(selected?"✓ "+selected.quantity:"+ Thêm")+'</button></div></div></article>';
    }).join(""):'<div class="message">Không tìm thấy món phù hợp. Thử từ khóa khác nhé.</div>';
  }
  function renderCart(){
    const rows=cartRows();
    const quantity=rows.reduce(function(s,x){return s+x.quantity;},0);
    const total=rows.reduce(function(s,x){return s+x.item.price*x.quantity;},0);
    $("cartCount").textContent=quantity;
    $("cartTotal").textContent=money.format(total);
    $("placeOrder").disabled=!rows.length;
    $("mobileCartJump").hidden=!rows.length;
    $("mobileCartJump").textContent=rows.length?quantity+" món · "+money.format(total)+" · Xem giỏ":"Giỏ hàng";
    $("cartItems").innerHTML=rows.length?rows.map(function(x){
      const view=presentationFor(x.item);
      return '<div class="cart-row"><img class="cart-thumb" src="'+foodImage(view)+'" alt=""><div><strong>'+esc(view.name)+'</strong><small>'+money.format(x.item.price*x.quantity)+'</small></div>'+
        '<div class="qty"><button type="button" data-cart="'+x.item.id+'" data-delta="-1" aria-label="Giảm số lượng">−</button><b>'+x.quantity+'</b><button type="button" data-cart="'+x.item.id+'" data-delta="1" aria-label="Tăng số lượng">+</button></div></div>';
    }).join(""):'<div class="empty">Giỏ hàng đang trống.<br>Chọn món để bắt đầu đơn hàng.</div>';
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
    const status=order.status||"Processing", displayStatus=status==="Pending"?"Processing":status, statusClass=status==="Processing"?"Pending":status, stages=["Processing","Preparing","Ready"], current=stages.indexOf(displayStatus);
    const progress=status==="Ready"?"82%":status==="Preparing"?"41%":"0%";
    const timeline=status==="Cancelled"?'<div class="cancel-msg">Đơn hàng đã được hủy.</div>':
      '<div class="timeline" style="--progress:'+progress+'">'+stages.map(function(step,index){
        return '<div class="step'+(index<current?" done":index===current?" current":"")+'"><i>'+(index<current?"✓":index+1)+'</i><span>'+esc(statusNames[step])+'</span></div>';
      }).join("")+'</div>';
    const items=(order.items||[]).map(function(item){return '<div class="track-row"><span>'+esc(presentationFor({menuItemName:item.menuItemName}).name)+' × '+item.quantity+'</span><strong>'+money.format(item.lineTotal)+'</strong></div>';}).join("");
    const canCancel=status==="Processing"||status==="Pending"||status==="Preparing";
    const estimate=order.estimatedPreparationMinutes!=null?'<div class="kitchen-estimate"><strong>Bếp dự kiến khoảng '+esc(order.estimatedPreparationMinutes)+' phút</strong><small>'+esc(order.kitchenNote)+' · '+esc(order.kitchenService)+'</small></div>':'';
    $("trackingContent").innerHTML='<div class="tracking-card"><div><div class="statusline"><span class="pill '+statusClass+'">'+esc(statusNames[status]||status)+'</span><small>'+
      (order.createdAt?new Date(order.createdAt).toLocaleTimeString("vi-VN",{hour:"2-digit",minute:"2-digit"}):"")+'</small></div>'+timeline+estimate+
      (canCancel?'<button id="cancelOrder" class="cancel-order" type="button">Hủy đơn hàng</button>':'')+'</div><div class="track-items">'+
      '<div class="track-row"><span>Người nhận</span><strong>'+esc(order.customerName)+'</strong></div>'+items+
      '<div class="track-row track-total"><span>Tổng cộng</span><strong>'+money.format(order.totalAmount)+'</strong></div></div></div>';
  }
  function wantedOrders(){
    const ids=new Set();
    if(state.order&&["Processing","Pending","Preparing"].includes(state.order.status))ids.add(Number(state.order.id));
    state.orders.forEach(function(o){if(["Processing","Pending","Preparing"].includes(o.status))ids.add(Number(o.id));});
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
    saveEstimate(order);
    state.order=order;
    try{localStorage.setItem("lastRestaurantOrderId",String(order.id));}catch(_){}
    renderTracking();await syncHub();
    try{state.order=mergeEstimate(await api("/orders/"+encodeURIComponent(order.id)),order);renderTracking();await syncHub();}catch(_){}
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
    const lines=(order.items||[]).map(function(item){return '<div class="order-line"><span>'+esc(presentationFor({menuItemName:item.menuItemName}).name)+'</span><span>× '+item.quantity+'</span></div>';}).join("");
    const time=order.createdAt?new Date(order.createdAt).toLocaleTimeString("vi-VN",{hour:"2-digit",minute:"2-digit"}):"";
    return '<article class="order-card"><header><strong>#'+esc(order.id)+'</strong><time>'+esc(time)+'</time></header><p>'+esc(order.customerName)+'</p><div class="order-lines">'+
      (lines||'<small>Chưa có chi tiết món</small>')+'</div><div class="order-sum"><span>Tổng đơn</span><span>'+money.format(order.totalAmount)+'</span></div></article>';
  }
  function renderBoard(){
    const map={Processing:["pendingLane","pendingLaneCount","pendingCount"],Preparing:["preparingLane","preparingLaneCount","preparingCount"],Ready:["readyLane","readyLaneCount","readyCount"],Cancelled:["cancelledLane","cancelledLaneCount","cancelledCount"]};
    Object.keys(map).forEach(function(status){
      const rows=state.orders.filter(function(o){return status==="Processing"?(o.status==="Processing"||o.status==="Pending"):o.status===status;}),ids=map[status];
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
    try{state.order=mergeEstimate(await api("/orders/"+encodeURIComponent(id)),readEstimate(id));renderTracking();await syncHub();}
    catch(_){try{localStorage.removeItem("lastRestaurantOrderId");}catch(__){}}
  }
  async function refreshOrder(){
    if(!state.order)return;
    try{state.order=mergeEstimate(await api("/orders/"+encodeURIComponent(state.order.id)),state.order);renderTracking();await syncHub();}catch(_){}
  }
  async function loadMenu(){
    try{state.menu=await api("/menu")||[];renderCategories();renderMenu();renderCart();}
    catch(error){$("menuMessage").textContent="Không tải được thực đơn: "+errorText(error);$("menuMessage").hidden=false;$("menuCount").textContent="Chưa kết nối được Order API";}
  }
  async function submitOrder(event){
    event.preventDefault();
    const name=$("customerName").value.trim();
    const items=cartRows().map(function(x){return{menuItemId:x.item.id,quantity:x.quantity};});
    if(!name||!items.length){toast("Nhập tên và chọn ít nhất một món nhé.",true);return;}
    const button=$("placeOrder");button.disabled=true;button.querySelector("span").textContent="Đang gửi đơn...";
    try{
      const accepted=await api("/orders",{method:"POST",headers:{"Content-Type":"application/json","Accept":"application/json"},body:JSON.stringify({customerName:name,items:items})});
      const order={id:accepted.orderId,status:accepted.status};
      state.cart.clear();renderCart();renderMenu();await followOrder(order);toast("Đã nhận đơn #"+order.id+" và đưa vào hàng đợi bếp.");
      $("trackingPanel").scrollIntoView({behavior:"smooth",block:"center"});refreshKitchen();
    }catch(error){toast(errorText(error)||"Chưa gửi được đơn.",true);}
    finally{button.querySelector("span").textContent="Gửi đơn đến bếp";button.disabled=state.cart.size===0;}
  }
  async function cancelOrder(){
    if(!state.order)return;
    try{state.order=mergeEstimate(await api("/orders/"+encodeURIComponent(state.order.id)+"/cancel",{method:"POST"}),state.order);renderTracking();await syncHub();await refreshKitchen();toast("Đơn #"+state.order.id+" đã được hủy.");}
    catch(error){toast(errorText(error)||"Không hủy được đơn.",true);}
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
  $("mobileCartJump").addEventListener("click",function(){$("checkoutForm").scrollIntoView({behavior:"smooth",block:"center"});});
  $("refreshKitchen").addEventListener("click",refreshKitchen);
  loadMenu();restoreOrder();connectHub();refreshKitchen();
  window.setInterval(refreshKitchen,5000);
  window.setInterval(function(){if(!window.signalR||!state.hub||state.hub.state!==signalR.HubConnectionState.Connected)refreshOrder();},4000);
})();
