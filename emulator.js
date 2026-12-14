import { XRDevice, metaQuest3, metaQuestTouchPlus, DevUI } from './vendor/emulator-runtime.js';
import { Vector3, Quaternion } from './vendor/three.module.js';

// 仅用于 localhost 的开发预览，原生 WebXR 可用时继续使用真实设备。
const nativeXR = navigator.xr && await navigator.xr.isSessionSupported('immersive-vr').catch(() => false);
if (!nativeXR) {
  const layout = {};
  for (const hand of ['left', 'right']) {
    const base = metaQuestTouchPlus.layout[hand];
    layout[hand] = {
      numHapticActuators: 1,
      gamepad: { ...base.gamepad, buttons: base.gamepad.buttons.slice(0, 6) },
    };
  }
  const device = new XRDevice({
    ...metaQuest3,
    name: 'WebXR 开发模拟 · PICO 4 Ultra 按钮布局',
    userAgent: navigator.userAgent,
    controllerConfig: {
      profileId: 'pico-4u',
      fallbackProfileIds: ['generic-trigger-squeeze-thumbstick'],
      layout,
    },
  });
  device.installRuntime({ forceInstall: true });
  device.installDevUI(DevUI);
  device.ipd = 0.064;
  device.stereoEnabled = true;
  device.position.set(0, 1.65, 0);
  device.controllers.left.position.set(-0.3, 1.35, -0.25);
  device.controllers.right.position.set(0.3, 1.4, -0.25);
  const applyPose = () => {
    const pose = input => ({
      position: [input.position.x, input.position.y, input.position.z],
      quaternion: [input.quaternion.x, input.quaternion.y, input.quaternion.z, input.quaternion.w],
    });
    device.devui.applyDefaultPose({
      headset: pose(device),
      controllers: { left: pose(device.controllers.left), right: pose(device.controllers.right) },
    });
  };
  applyPose();
  window.SHANGHAI_EMULATOR = device;

  const controls = document.createElement('aside');
  controls.id = 'emulator-controls';
  controls.setAttribute('aria-label', '本地 VR 模拟器');
  controls.innerHTML = '<strong>本地 WebXR 模拟</strong><button id="emulator-mouse" type="button">鼠标瞄准</button><button id="emulator-crouch" type="button">模拟蹲下</button><button id="emulator-stereo" type="button">切换单眼</button><button id="emulator-end" type="button">结束 VR</button><a href="./">普通试玩</a>';
  document.body.append(controls);
  const style = document.createElement('style');
  style.textContent = '#emulator-controls{position:fixed;z-index:10001;left:50%;top:64px;transform:translateX(-50%);display:flex;gap:12px;align-items:center;padding:9px 13px;background:#132c28ed;border:1px solid #c6a469;color:#e8dbc0;font:11px sans-serif;white-space:nowrap}#emulator-controls strong{color:#e8bc7c}#emulator-controls button{background:#345345;border:1px solid #729575;color:#eadcc0;padding:6px 10px;font:11px sans-serif;cursor:pointer}#emulator-controls a{color:#b9cdbb}';
  document.head.append(style);
  document.getElementById('emulator-crouch').addEventListener('click', e => {
    const crouched = device.position.y < 1;
    device.position.y = crouched ? 1.65 : 0.83;
    applyPose();
    e.target.textContent = crouched ? '模拟蹲下' : '恢复站立';
  });
  document.getElementById('emulator-stereo').addEventListener('click', e => {
    device.stereoEnabled = !device.stereoEnabled;
    e.target.textContent = device.stereoEnabled ? '切换单眼' : '切换双眼';
  });
  document.getElementById('emulator-end').addEventListener('click', () => device.activeSession?.end());
  let mouseMode = false, previousStereo = true;
  document.getElementById('emulator-mouse').addEventListener('click', e => {
    mouseMode = !mouseMode;
    if (mouseMode) {
      previousStereo = device.stereoEnabled;
      device.stereoEnabled = false;
      device.controlMode = 'programmatic';
      device.controllers.right.position.set(device.position.x + 0.05, device.position.y - 0.12, device.position.z - 0.2);
    } else {
      applyPose();
      device.controlMode = 'manual';
      device.stereoEnabled = previousStereo;
    }
    document.getElementById('emulator-stereo').textContent = device.stereoEnabled ? '切换单眼' : '切换双眼';
    e.target.textContent = mouseMode ? '手柄面板' : '鼠标瞄准';
  });
  const active = () => mouseMode && window.SHANGHAI_VR?.snapshot().xr;
  const forward = new Vector3(0, 0, -1);
  const aim = event => {
    if (!active()) return;
    const width = innerWidth / (device.stereoEnabled ? 2 : 1);
    const x = (event.clientX % width) / width * 2 - 1;
    const y = 1 - event.clientY / innerHeight * 2;
    const spread = Math.tan(device.fovy / 2);
    const direction = new Vector3(x * spread * width / innerHeight, y * spread, -1)
      .normalize().applyQuaternion(new Quaternion(device.quaternion.x, device.quaternion.y, device.quaternion.z, device.quaternion.w));
    const distance = window.SHANGHAI_VR.snapshot().panel ? 1.8 : 12;
    const target = new Vector3(device.position.x, device.position.y, device.position.z).addScaledVector(direction, distance);
    const right = device.controllers.right;
    target.sub(new Vector3(right.position.x, right.position.y, right.position.z)).normalize();
    right.quaternion.copy(new Quaternion().setFromUnitVectors(forward, target));
  };
  // 输入仍经过模拟手柄的 WebXR 事件；短按至少保留到一帧，防止被合并丢失。
  const release = (controller, id) => requestAnimationFrame(() =>
    requestAnimationFrame(() => controller.updateButtonValue(id, 0)));
  // 右键拖拽支持在模拟 VR 模式下 360° 转动头显视角
  let emuDragging = false, emuLastX = 0, emuLastY = 0, emuYaw = 0, emuPitch = 0;
  const applyHeadLook = () => {
    const qy = new Quaternion().setFromAxisAngle(new Vector3(0, 1, 0), emuYaw);
    const qx = new Quaternion().setFromAxisAngle(new Vector3(1, 0, 0), emuPitch);
    device.quaternion.copy(qy.multiply(qx));
  };
  addEventListener('pointermove', e => {
    if (emuDragging && active()) {
      emuYaw -= (e.clientX - emuLastX) * 0.005;
      emuPitch = Math.max(-0.95, Math.min(1.05, emuPitch - (e.clientY - emuLastY) * 0.004));
      emuLastX = e.clientX; emuLastY = e.clientY;
      applyHeadLook();
      return;
    }
    aim(e);
  });
  addEventListener('pointerdown', e => {
    if (!active() || e.target.closest?.('button,a,input')) return;
    if (e.button === 2) {
      emuDragging = true; emuLastX = e.clientX; emuLastY = e.clientY;
      return;
    }
    if (e.button !== 0) return;
    aim(e);
    device.controllers.right.updateButtonValue('trigger', 1);
  });
  addEventListener('pointerup', () => { emuDragging = false; if (active()) release(device.controllers.right, 'trigger'); });
  addEventListener('pointercancel', () => { emuDragging = false; device.controllers.right.updateButtonValue('trigger', 0); });
  addEventListener('keydown', e => {
    if (!active() || e.repeat || e.target.closest?.('input,textarea')) return;
    if (e.code === 'KeyR' || e.code === 'KeyQ') device.controllers.left.updateButtonValue('trigger', 1);
    if (e.code === 'KeyP') device.controllers.right.updateButtonValue('b-button', 1);
    if (e.code === 'KeyE') device.controllers.right.updateButtonValue('a-button', 1);
    if (e.code === 'Space') { e.preventDefault(); device.position.y = 0.83; }
  });
  addEventListener('keyup', e => {
    if (!active()) return;
    if (e.code === 'KeyR' || e.code === 'KeyQ') release(device.controllers.left, 'trigger');
    if (e.code === 'KeyP') release(device.controllers.right, 'b-button');
    if (e.code === 'KeyE') release(device.controllers.right, 'a-button');
    if (e.code === 'Space') device.position.y = 1.65;
  });
}
