const idleLayoutMs=900, motionQuietMs=400;
function idleScanDecision({now,nextLayout,lastMotion,hasFeedback,needsRecovery}) {
  if(needsRecovery || !hasFeedback) return now>=nextLayout?'read':'wait';
  if(now>=nextLayout && now-lastMotion>=motionQuietMs)return 'read';
  return 'feedback';
}
const discoveryLayoutMs=450;
module.exports={idleScanDecision,idleLayoutMs,motionQuietMs,discoveryLayoutMs};
