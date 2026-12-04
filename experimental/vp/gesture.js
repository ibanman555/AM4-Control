// Only pointer/keyboard input can schedule a write. Feedback is display-only.
function gainGesture(write, change, fail) {
  let pending, active, busy=false, held=false, target=null, confirmed=null, expiry;
  function reset(){
    clearTimeout(expiry);pending=null;held=false;target=null;change();
  }
  async function pump(){
    if(busy || !pending)return;
    const item=pending;
    pending=null;busy=true;
    try {
      await write(item.token,item.value);
      if(active===item.token && target===item.value && !held && !pending) settle();
    } catch {
      if(active===item.token){reset();fail();}
    } finally { busy=false;if(pending)pump(); }
  }
  function settle(){
    clearTimeout(expiry);
    if(target===confirmed){target=null;change();return;}
    expiry=setTimeout(()=>{
      if(target!==null){target=null;change();fail();}
    },1000);
  }
  return {
    feedback(token,value){
      if(active!==token){active=token;reset();}
      confirmed=value;
      if(!held && !busy && !pending && confirmed===target){clearTimeout(expiry);target=null;}
      change();
    },
    input(value){
      if(!active || !Number.isInteger(value) || value<0 || value>1000)return;
      clearTimeout(expiry);held=true;
      if(value!==target){target=value;pending={token:active,value};pump();}
      change();
    },
    release(){held=false;if(!pending && !busy && target!==null)settle();},
    cancel:reset,
    position(){return target ?? confirmed;}
  };
}
