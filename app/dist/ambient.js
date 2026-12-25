// Aya's endless motions (petals, breathing, blinking, glancing) are CSS animations, but the browser
// would redraw them at the monitor's full rate, up to 180 times a second. They are slow, so this
// steps them about 30 times a second instead. Springs and other short motions keep the full rate.
const AMBIENT_FRAME_MS = 33;

let ambientTimer = null;
let ambientSteppedAt = 0;

function startAmbient() {
  if (ambientTimer) return;
  ambientSteppedAt = performance.now();
  ambientTimer = setInterval(stepAmbient, AMBIENT_FRAME_MS);
}

function stopAmbient() {
  clearInterval(ambientTimer);
  ambientTimer = null;
}

function stepAmbient() {
  const now = performance.now();
  const elapsed = now - ambientSteppedAt;
  ambientSteppedAt = now;
  for (const animation of document.getAnimations()) {
    if (animation.effect.getTiming().iterations !== Infinity) continue;
    if (animation.playState === "running") animation.pause();
    animation.currentTime = (animation.currentTime ?? 0) + elapsed;
  }
}
