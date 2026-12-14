import * as THREE from './vendor/three.module.js';
import { createGame, startGame, togglePause, reload, shoot, damage, step, STAGES, EQUIPMENT, isPresent, equip, takePhoto } from './simulation.js';
import { loadAssets, buildWorld, createGun, createPhotoCamera, createSoldier, createBoard, sharedSphere } from './world.js';

const $ = id => document.getElementById(id);
const reducedMotion = matchMedia('(prefers-reduced-motion: reduce)').matches;
let game = createGame();
let renderer, scene, camera, rig, world;
let audio, noise;
let desktopFiring = false, crouching = false, lastTime = 0, hudTime = 0, fadeInLeft = 0;
let shownPhase = '', message = '', messageLeft = 0, hitLeft = 0, hurtLeft = 0;
let xrStarting = false, assetsReady = false;
// Desktop 360° free-look state (accumulated yaw, clamped pitch)
let lookYaw = 0, lookPitch = 0;
let lookDragging = false, dragLastX = 0, dragLastY = 0;
const lookKeys = { left: false, right: false, up: false, down: false };

const pointer = new THREE.Vector2(0, 0);
const raycaster = new THREE.Raycaster();
const blockerRay = new THREE.Raycaster();
const tempPosition = new THREE.Vector3();
const tempDirection = new THREE.Vector3();
const headPosition = new THREE.Vector3();
const muzzlePosition = new THREE.Vector3();
const enemies = new Map();
const controllers = [];
const particles = [];
const sparkMaterial = new THREE.MeshBasicMaterial({ color: '#f7d49a', transparent: true });
const tracerMaterial = new THREE.MeshBasicMaterial({ color: '#efc47a', transparent: true, opacity: 0.72 });
const tracerGeometry = new THREE.CylinderGeometry(0.0045, 0.0045, 1, 4);
const up = new THREE.Vector3(0, 1, 0);
let desktopGun, wrist, vrPanel, vrVeil, filmPrint;
const vrButtons = [];

function initAudio() {
  if (!audio) {
    audio = new AudioContext();
    noise = audio.createBuffer(1, audio.sampleRate * 0.2, audio.sampleRate);
    const data = noise.getChannelData(0);
    for (let i = 0; i < data.length; i++) data[i] = (Math.random() * 2 - 1) * (1 - i / data.length);
  }
  if (audio.state === 'suspended') audio.resume().catch(() => {});
}

function sound(kind) {
  if (!audio || audio.state !== 'running') return;
  const now = audio.currentTime;
  const gain = audio.createGain();
  gain.connect(audio.destination);
  if (kind === 'shot' || kind === 'enemy') {
    const source = audio.createBufferSource();
    source.buffer = noise;
    const filter = audio.createBiquadFilter();
    filter.type = 'lowpass';
    filter.frequency.value = kind === 'shot' ? 2400 : 700;
    source.connect(filter).connect(gain);
    gain.gain.setValueAtTime(kind === 'shot' ? 0.14 : 0.055, now);
    gain.gain.exponentialRampToValueAtTime(0.001, now + 0.16);
    source.start(now);
    source.stop(now + 0.18);
  } else {
    const tone = audio.createOscillator();
    tone.type = kind === 'photo' || kind === 'reload' ? 'triangle' : 'sine';
    tone.frequency.setValueAtTime(kind === 'photo' ? 1350 : kind === 'hit' ? 880 : kind === 'reload' ? 310 : 520, now);
    tone.frequency.exponentialRampToValueAtTime(kind === 'hit' ? 450 : 170, now + 0.12);
    gain.gain.setValueAtTime(0.055, now);
    gain.gain.exponentialRampToValueAtTime(0.001, now + 0.14);
    tone.connect(gain);
    tone.start(now);
    tone.stop(now + 0.15);
  }
}

function toast(text, duration = 1.8) {
  message = text;
  messageLeft = duration;
}

function clearInputs() {
  desktopFiring = false;
  crouching = false;
  lookDragging = false;
  lookKeys.left = lookKeys.right = lookKeys.up = lookKeys.down = false;
  for (const controller of controllers) {
    controller.userData.firing = false;
    controller.userData.previous = controller.userData.source?.gamepad?.buttons.map(b => b.pressed) || [];
  }
}

function createHandheld() {
  const item = new THREE.Group(), body = createGun(), photo = createPhotoCamera();
  photo.visible = false;
  item.add(body, photo);
  item.userData = { ...body.userData, body, photo, shutterLeft: 0 };
  return item;
}

function showEquipment() {
  if (!desktopGun) return;
  const photo = game.equipment === 'camera';
  for (const item of [desktopGun, ...controllers.map(c => c.userData.gun)]) {
    if (!item) continue;
    item.userData.body.visible = !photo;
    item.userData.photo.visible = photo;
    item.userData.flashLeft = 0;
  }
  document.body.classList.toggle('using-camera', photo);
}

function switchEquipment(id) {
  if (!equip(game, id)) return;
  desktopFiring = false;
  for (const controller of controllers) controller.userData.firing = false;
  showEquipment();
  toast(game.equipment === 'camera' ? '四海照相馆 · 对准身影，按一次快门收影' : '已换回冲锋枪');
  updateHUD();
}

function resetEnemies() {
  for (const model of enemies.values()) {
    scene.remove(model);
    if (model.userData.mixer) {
      model.userData.mixer.stopAllAction();
      model.userData.mixer.uncacheRoot(model.userData.character);
    }
    model.userData.ring?.geometry.dispose();
    model.userData.ring?.material.dispose();
    model.userData.shadowDisc?.geometry.dispose();
    model.userData.shadowDisc?.material.dispose();
    model.userData.gun?.userData.flash?.geometry?.dispose();
    model.userData.gun?.userData.flash?.material?.dispose();
    for (const g of model.userData.proxyGeos || []) g.dispose();
    model.userData.proxyMat?.dispose();
  }
  enemies.clear();
  for (const enemy of game.enemies) {
    const model = createSoldier(enemy);
    scene.add(model);
    enemies.set(enemy.id, model);
  }
}

function applyDesktopLook() {
  if (renderer.xr.isPresenting || game.phase === 'ready') return;
  rig.rotation.y = lookYaw;
  camera.rotation.order = 'YXZ';
  camera.rotation.set(lookPitch, 0, 0);
}

function begin() {
  if (!assetsReady) return;
  initAudio();
  clearInputs();
  document.activeElement?.blur();
  for (const particle of particles) scene.remove(particle.mesh);
  particles.length = 0;
  game = createGame();
  startGame(game);
  lookYaw = 0;
  lookPitch = 0;
  rig.position.set(0, 0, STAGES[0].z);
  rig.rotation.set(0, 0, 0);
  camera.position.set(0, 1.65, 0);
  camera.rotation.set(0, 0, 0);
  pointer.set(0, 0);
  shownPhase = '';
  hitLeft = hurtLeft = 0;
  fadeInLeft = 0;
  $('crosshair').style.left = '50%';
  $('crosshair').style.top = '50%';
  document.body.classList.add('in-game');
  $('hud').hidden = false;
  $('result').hidden = true;
  desktopGun.visible = !renderer.xr.isPresenting;
  showEquipment();
  resetEnemies();
  toast(renderer.xr.isPresenting
    ? '右扳机使用 · A / X 换装备 · 自由转头环顾360°街景'
    : '左键瞄准使用 · 右键拖拽或 A/D 360°转头 · E 换装备', 4.0);
  updatePhase();
  updateHUD();
}

async function menu() {
  clearInputs();
  const session = renderer.xr.getSession();
  if (session) {
    await session.end();
  }
  game = createGame();
  for (const model of enemies.values()) model.visible = false;
  lookYaw = 0;
  lookPitch = 0;
  rig.position.set(0, 0, 7);
  rig.rotation.set(0, 0, 0);
  camera.position.set(-0.3, 2.15, 1.8);
  camera.lookAt(1.8, 1.85, -18);
  document.body.classList.remove('in-game', 'immersive');
  $('hud').hidden = true;
  $('result').hidden = true;
  if (desktopGun) desktopGun.visible = false;
  vrPanel.mesh.visible = false;
  $('fade').style.opacity = '0';
  vrVeil.material.opacity = 0;
  shownPhase = 'ready';
}

function pause() {
  const before = game.phase;
  togglePause(game);
  if (before === game.phase) return;
  clearInputs();
  updatePhase();
}

function requestReload() {
  if (game.equipment !== 'gun') return;
  if (reload(game)) {
    sound('reload');
    toast('更换弹匣', 1.25);
  } else if (game.phase === 'playing' && game.reserve === 0) {
    toast('备用弹药已用尽');
  }
}

function currentHead() {
  if (renderer.xr.isPresenting) {
    const views = renderer.xr.getCamera().cameras;
    if (views.length) {
      headPosition.setFromMatrixPosition(views[0].matrix);
      if (views.length > 1) {
        headPosition.add(tempPosition.setFromMatrixPosition(views[1].matrix)).multiplyScalar(0.5);
      }
      rig.updateWorldMatrix(true, false);
      return headPosition.applyMatrix4(rig.matrixWorld);
    }
  }
  camera.getWorldPosition(headPosition);
  return headPosition;
}

function getAim(controller) {
  if (controller) {
    controller.updateWorldMatrix(true, false);
    tempPosition.setFromMatrixPosition(controller.matrixWorld);
    tempDirection.set(0, 0, -1).transformDirection(controller.matrixWorld);
    raycaster.set(tempPosition, tempDirection);
  } else {
    rig.updateWorldMatrix(true, true);
    raycaster.setFromCamera(pointer, camera);
  }
}

function spark(position, amount = 5) {
  for (let i = 0; i < amount; i++) {
    const mesh = new THREE.Mesh(sharedSphere, sparkMaterial);
    mesh.scale.setScalar(0.022 + i * 0.003);
    mesh.position.copy(position);
    scene.add(mesh);
    particles.push({
      mesh, life: 0.25, total: 0.25,
      velocity: new THREE.Vector3(Math.sin(i * 8) * 1.8, 1 + (i % 3), Math.cos(i * 7) * 1.8),
    });
  }
}

function tracer(from, to, hostile = false) {
  const distance = from.distanceTo(to);
  if (distance < 0.01) return;
  const mesh = new THREE.Mesh(tracerGeometry, tracerMaterial);
  mesh.position.copy(from).add(to).multiplyScalar(0.5);
  mesh.scale.y = distance;
  mesh.quaternion.setFromUnitVectors(up, to.clone().sub(from).normalize());
  scene.add(mesh);
  particles.push({ mesh, life: hostile ? 0.12 : 0.045, total: 0.12 });
}

function pulse(controller, strength = 0.25) {
  const actuator = controller?.userData.source?.gamepad?.hapticActuators?.[0];
  if (actuator?.pulse) {
    const result = actuator.pulse(strength, 45);
    result?.catch?.(() => {});
  }
}

function playClip(model, name, fade = 0.12) {
  const ud = model.userData;
  if (!ud.actions || !ud.actions[name]) return;
  if (ud.currentClip === name && !['fire', 'hit'].includes(name)) return;
  const prev = ud.actions[ud.currentClip];
  const next = ud.actions[name];
  next.reset();
  next.play();
  if (prev && prev !== next) next.crossFadeFrom(prev, fade, false);
  ud.currentClip = name;
}

function fire(controller = null) {
  const photo = game.equipment === 'camera';
  if (game.phase !== 'playing' || (photo ? game.photoLeft > 0 : game.cooldown > 0 || game.reloadLeft > 0)) return;
  getAim(controller);
  const targets = [];
  for (const enemy of game.enemies) {
    if (isPresent(enemy)) {
      const model = enemies.get(enemy.id);
      if (model?.userData.hitProxies) {
        model.updateWorldMatrix(true, true);
        for (const proxy of model.userData.hitProxies) targets.push(proxy);
      }
    }
  }
  raycaster.far = 75;
  const obstacle = raycaster.intersectObjects(world.blockers, false)[0];
  const target = raycaster.intersectObjects(targets, false)[0];
  const actualHit = target && (!obstacle || target.distance < obstacle.distance) ? target : null;

  if (photo) {
    const result = takePhoto(game, actualHit?.object.userData.enemyId);
    if (!result) return;
    const item = controller?.userData.gun || desktopGun;
    item.userData.shutterLeft = 0.18;
    sound('photo');
    pulse(controller, 0.15);
    if (result.captured) {
      const capturedModel = enemies.get(actualHit.object.userData.enemyId);
      if (capturedModel) {
        capturedModel.userData.captureAge = 0.001;
        playClip(capturedModel, 'capture', 0.06);
      }
      const print = filmPrint.clone();
      print.position.copy(actualHit.point);
      print.position.y = 1.42;
      print.position.z += 0.25;
      print.lookAt(currentHead());
      scene.add(print);
      particles.push({ mesh: print, total: 0.9, life: 0.9, print: true });
    }
    toast(result.captured ? `收影成功 · 第 ${game.captures} 张底片` : '空镜 · 让取景框中心对准身影', 1.1);
    updateHUD();
    return;
  }

  const result = shoot(game, actualHit && {
    id: actualHit.object.userData.enemyId,
    headshot: actualHit.object.userData.headshot,
  });
  if (!result) return;
  if (result.kind !== 'shot') {
    toast(result.kind === 'reload' ? '弹匣已空 · 正在换弹' : '弹药耗尽', 1.3);
    return;
  }
  const gun = controller?.userData.gun || desktopGun;
  gun.userData.flashLeft = reducedMotion ? 0 : 0.045;
  gun.userData.flash.visible = !reducedMotion;
  gun.userData.muzzle.getWorldPosition(muzzlePosition);
  const end = actualHit?.point || obstacle?.point || raycaster.ray.at(48, new THREE.Vector3());
  tracer(muzzlePosition, end);
  if (actualHit || obstacle) spark(end, result.hit ? 6 : 3);
  sound('shot');
  pulse(controller);
  if (result.hit) {
    hitLeft = 0.13;
    sound('hit');
    const hitModel = enemies.get(result.id);
    if (hitModel && !result.killed) playClip(hitModel, 'hit', 0.05);
    if (result.killed) toast(result.headshot ? '精准爆头 +180' : '击倒敌人 +100', 0.75);
  }
}

function enemyFire(event) {
  if (game.phase !== 'playing') return;
  const enemy = game.enemies.find(e => e.id === event.id);
  const model = enemies.get(event.id);
  if (!enemy || !model || !isPresent(enemy)) return;
  model.updateWorldMatrix(true, true);
  const from = new THREE.Vector3();
  model.userData.gun.userData.muzzle.getWorldPosition(from);
  const head = currentHead().clone();
  const vector = head.clone().sub(from);
  const distance = vector.length();
  blockerRay.set(from, vector.normalize());
  blockerRay.far = distance;
  const obstacle = blockerRay.intersectObjects(world.blockers, false)[0];
  tracer(from, obstacle?.point || head, true);
  model.userData.gun.userData.flashLeft = 0.065;
  playClip(model, 'fire', 0.04);
  sound('enemy');
  if (obstacle && obstacle.distance < distance - 0.08) {
    spark(obstacle.point, 2);
    toast('掩体挡住了子弹', 0.8);
  } else if (damage(game, event.damage)) {
    hurtLeft = 0.45;
    for (const controller of controllers) pulse(controller, 0.5);
    toast('受到攻击 · 蹲到木箱后躲避', 1.1);
  }
}

function drawWrist() {
  const { ctx, texture } = wrist;
  const photo = game.equipment === 'camera';
  ctx.clearRect(0, 0, 768, 256);
  ctx.fillStyle = '#102823ee'; ctx.fillRect(0, 0, 768, 256);
  ctx.strokeStyle = '#bfaa75'; ctx.lineWidth = 5; ctx.strokeRect(4, 4, 760, 248);
  ctx.textBaseline = 'top';
  ctx.fillStyle = '#c6d1b8'; ctx.font = '25px sans-serif';
  ctx.fillText(STAGES[game.stage].name, 30, 20);
  ctx.fillText('生命', 30, 75); ctx.fillText(photo ? '收影相机 · 已收影' : '冲锋枪 · 弹药 / 备用', 340, 75);
  ctx.font = 'bold 64px monospace'; ctx.fillStyle = game.health < 30 ? '#ef9871' : '#e7d7a7';
  ctx.fillText(String(game.health), 30, 105);
  ctx.fillStyle = '#e7d7a7';
  ctx.fillText(photo ? `${game.captures} 张` : `${game.ammo} / ${game.reserve}`, 340, 105);
  ctx.font = '25px sans-serif'; ctx.fillStyle = '#adbea7';
  ctx.fillText(`${photo ? game.photoLeft > 0 ? '过片中…' : '可拍摄' : game.reloadLeft > 0 ? '换弹中…' : '左扳机换弹'} · A/X 换装备 · B/Y 暂停`, 30, 204);
  texture.needsUpdate = true;
}

function updateHUD() {
  const street = STAGES[game.stage];
  $('stage-number').textContent = street.label;
  $('stage-title').textContent = street.name;
  const remaining = game.enemies.filter(e => !e.dead && !e.captured).length;
  $('remaining').textContent = `剩余敌人 ${remaining} / ${street.count}`;
  $('score').textContent = String(game.score).padStart(6, '0');
  $('health').textContent = game.health;
  $('health-bar').style.width = `${game.health}%`;
  $('health-bar').style.background = game.health < 30 ? '#df9275' : '#9dc6a0';
  const photo = game.equipment === 'camera';
  $('item-name').textContent = EQUIPMENT[game.equipment];
  $('ammo').textContent = photo ? game.captures : game.ammo;
  $('ammo-divider').hidden = photo;
  $('reserve').textContent = photo ? ' 张底片' : game.reserve;
  $('combo').textContent = game.combo > 1 ? `${game.combo} 连击` : '';
  $('reload-label').textContent = photo ? game.photoLeft > 0 ? `过片 ${game.photoLeft.toFixed(1)}s` : '快门就绪' :
    game.reloadLeft > 0 ? `换弹中 ${game.reloadLeft.toFixed(1)}s` : 'R 换弹';
  $('notice').textContent = messageLeft > 0 ? message : '';
  drawWrist();
}

function stats() {
  return {
    score: game.score,
    kills: game.kills, captures: game.captures, photos: game.photos, shots: game.shots,
    accuracy: game.shots ? `${Math.round(game.hits / game.shots * 100)}%` : '—',
  };
}

function positionVRPanel() {
  const head = currentHead();
  if (renderer.xr.isPresenting) {
    tempDirection.set(0, 0, -1).transformDirection(renderer.xr.getCamera().matrix)
      .transformDirection(rig.matrixWorld);
  } else camera.getWorldDirection(tempDirection);
  tempDirection.y = 0;
  if (tempDirection.lengthSq() < 0.001) tempDirection.set(0, 0, -1);
  tempDirection.normalize();
  vrPanel.mesh.position.copy(head).addScaledVector(tempDirection, 1.8);
  vrPanel.mesh.position.y = Math.max(1, head.y - 0.06);
  vrPanel.mesh.lookAt(head.x, vrPanel.mesh.position.y, head.z);
  vrPanel.mesh.updateWorldMatrix(true, true);
}

function drawVRPanel(title, description, action) {
  const { ctx, texture } = vrPanel;
  ctx.fillStyle = '#162d27'; ctx.fillRect(0, 0, 1024, 768);
  ctx.strokeStyle = '#c9ac72'; ctx.lineWidth = 4; ctx.strokeRect(8, 8, 1008, 752);
  ctx.textAlign = 'center'; ctx.textBaseline = 'middle';
  ctx.fillStyle = '#c9ac72'; ctx.font = '26px sans-serif';
  ctx.fillText('上海滩 · VR', 512, 69);
  ctx.font = 'bold 60px "Songti SC", "SimSun", serif'; ctx.fillStyle = '#ede1c4';
  ctx.fillText(title, 512, 178);
  ctx.font = '28px sans-serif'; ctx.fillStyle = '#b9c7ab';
  ctx.fillText(description, 512, 275);
  if (game.phase !== 'paused') {
    const s = stats();
    ctx.fillText(`得分 ${s.score}   击倒 ${s.kills}   收影 ${s.captures}   射击命中率 ${s.accuracy}`, 512, 362);
  }
  ctx.fillStyle = '#e0b875'; ctx.fillRect(144, 464, 736, 102);
  ctx.fillStyle = '#20372c'; ctx.font = 'bold 35px sans-serif'; ctx.fillText(action, 512, 516);
  ctx.fillStyle = '#bac6ac'; ctx.font = '30px sans-serif';
  ctx.fillText('返回主菜单', 512, 644);
  ctx.font = '23px sans-serif'; ctx.fillStyle = '#8caa91';
  ctx.fillText('手柄指向按钮，按扳机选择', 512, 719);
  texture.needsUpdate = true;
  vrPanel.mesh.visible = renderer.xr.isPresenting;
  positionVRPanel();
}

function resultAction() {
  if (game.phase === 'paused') pause();
  else if (['won', 'lost'].includes(game.phase)) begin();
}

function updatePhase() {
  if (shownPhase === game.phase) return;
  shownPhase = game.phase;
  if (game.phase === 'playing') {
    $('result').hidden = true;
    vrPanel.mesh.visible = false;
    return;
  }
  if (!['paused', 'won', 'lost'].includes(game.phase)) return;
  clearInputs();
  const paused = game.phase === 'paused';
  const won = game.phase === 'won';
  const title = paused ? '战斗暂停' : won ? '突围成功' : '突围未成';
  const description = paused ? '战斗已暂停，准备好后继续。' :
    won ? '三段街区已清空，你守住了这条街。' : '先蹲下避弹，再起身反击。';
  const action = paused ? '继续战斗' : '再战一次';
  $('result-eyebrow').textContent = paused ? '中场休息' : won ? '任务完成' : '任务失败';
  $('result-title').textContent = title;
  $('result-description').textContent = description;
  $('result-action').firstChild.textContent = `${action} `;
  const s = stats();
  $('result-stats').innerHTML = paused ? '' :
    `<div class="result-stat"><span>${s.score}</span><small>得分</small></div><div class="result-stat"><span>${s.kills}</span><small>击倒</small></div><div class="result-stat"><span>${s.captures}</span><small>收影</small></div><div class="result-stat"><span>${s.accuracy}</span><small>射击命中率</small></div>`;
  $('result').hidden = false;
  drawVRPanel(title, description, action);
}

function handleVRMenu(controller) {
  if (!vrPanel.mesh.visible) return;
  getAim(controller);
  raycaster.far = 5;
  const target = raycaster.intersectObjects(vrButtons, false)[0];
  if (!target) return;
  if (target.object.userData.action === 'continue') resultAction();
  else menu().catch(showError);
}

function setupControllers() {
  for (let i = 0; i < 2; i++) {
    const controller = renderer.xr.getController(i);
    controller.userData = { source: null, firing: false, previous: [], gun: createHandheld() };
    const gun = controller.userData.gun;
    controller.add(gun);
    gun.visible = false;
    const line = new THREE.Line(
      new THREE.BufferGeometry().setFromPoints([new THREE.Vector3(), new THREE.Vector3(0, 0, -1)]),
      new THREE.LineBasicMaterial({ color: '#d4b47a', transparent: true, opacity: 0.35 }),
    );
    line.scale.z = 20;
    line.visible = false;
    controller.add(line);
    controller.userData.line = line;
    controller.addEventListener('connected', e => {
      controller.userData.source = e.data;
      const left = e.data.handedness === 'left';
      gun.visible = !left;
      line.visible = true;
      if (left) {
        controller.add(wrist.mesh);
        wrist.mesh.position.set(-0.04, 0.1, -0.22);
        wrist.mesh.rotation.set(-0.65, 0, 0);
        wrist.mesh.visible = true;
      }
    });
    controller.addEventListener('disconnected', () => {
      controller.userData.source = null;
      controller.userData.firing = false;
      controller.userData.previous = [];
      gun.visible = false;
      line.visible = false;
      if (wrist.mesh.parent === controller) wrist.mesh.visible = false;
      if (game.phase === 'playing') pause();
    });
    controller.addEventListener('selectstart', () => {
      initAudio();
      if (game.phase !== 'playing') {
        handleVRMenu(controller);
        return;
      }
      if (controller.userData.source?.handedness === 'left') {
        requestReload();
      } else {
        controller.userData.firing = game.equipment === 'gun';
        fire(controller);
      }
    });
    controller.addEventListener('selectend', () => { controller.userData.firing = false; });
    rig.add(controller);
    controllers.push(controller);
  }
}

function pollControllers() {
  for (const controller of controllers) {
    const buttons = controller.userData.source?.gamepad?.buttons;
    if (!buttons) continue;
    const previous = controller.userData.previous;
    if (buttons[5]?.pressed && !previous[5]) pause();
    if (buttons[4]?.pressed && !previous[4]) switchEquipment();
    if (buttons[1]?.pressed && !previous[1]) requestReload();
    controller.userData.previous = buttons.map(b => b.pressed);
    controller.userData.line.material.color.set(game.phase === 'playing' ? '#d4b47a' : '#bfe1bc');
    if (controller.userData.firing) fire(controller);
  }
}

async function enterVR() {
  if (!assetsReady || xrStarting || renderer.xr.isPresenting) return;
  xrStarting = true;
  $('vr-start').disabled = true;
  initAudio();
  try {
    const session = await navigator.xr.requestSession('immersive-vr', {
      requiredFeatures: ['local-floor'],
      optionalFeatures: ['bounded-floor'],
    });
    session.addEventListener('visibilitychange', () => {
      if (session.visibilityState !== 'visible' && game.phase === 'playing') pause();
    });
    session.addEventListener('end', () => {
      clearInputs();
      document.body.classList.remove('immersive');
      if (desktopGun) desktopGun.visible = game.phase !== 'ready';
      vrPanel.mesh.visible = false;
      if (game.phase === 'playing') pause();
      $('vr-start').disabled = false;
      $('vr-label').textContent = '进入 VR 战场';
    });
    document.body.classList.add('immersive');
    await renderer.xr.setSession(session);
    begin();
  } catch (error) {
    document.body.classList.remove('immersive');
    $('vr-note').textContent = error.name === 'NotAllowedError' ?
      'VR 权限未开启，请在 PICO 浏览器中允许进入 VR 后重试。' :
      `未能进入 VR：${error.message}。请确认使用 PICO 浏览器和安全地址。`;
    $('vr-start').disabled = false;
  } finally {
    xrStarting = false;
  }
}

async function detectVR() {
  if (!assetsReady) return;
  $('desktop-start').disabled = false;
  if (!window.isSecureContext) {
    $('vr-label').textContent = 'VR 需要安全地址';
    $('vr-note').textContent = '请使用 HTTPS；通过 USB 连接头显时，可用 adb reverse 后在头显打开 http://localhost:5178。';
    return;
  }
  try {
    const supported = Boolean(navigator.xr && await navigator.xr.isSessionSupported('immersive-vr'));
    $('vr-start').disabled = !supported;
    $('vr-label').textContent = supported ? (window.SHANGHAI_EMULATOR ? '进入模拟 VR' : '进入 VR 战场') : '在 PICO 上进入 VR';
    $('vr-note').textContent = window.SHANGHAI_EMULATOR ?
      '本地 WebXR 模拟已就绪：可验证双眼视图、360° 头部姿态、PICO 手柄按钮布局与 VR 菜单。' : supported ?
      '已检测到 VR 支持。戴好头显、拿起手柄，点击进入战场。' :
      '当前设备未检测到 VR。电脑可先桌面试玩（支持右键拖拽 / A,D 360° 转头）；PICO 浏览器可进入 VR。';
  } catch {
    $('vr-label').textContent = 'VR 检测未完成';
    $('vr-note').textContent = '请在 PICO 浏览器中打开，确认已允许 VR 权限。电脑可先桌面试玩。';
  }
}

function updateModels(dt) {
  for (const enemy of game.enemies) {
    const model = enemies.get(enemy.id);
    if (!model) continue;
    const ud = model.userData;
    const capturing = enemy.captured && ud.captureAge > 0 && ud.captureAge < 0.35;
    model.visible = enemy.active && (!enemy.captured || capturing) && (!enemy.dead || enemy.deathAge < 0.72);
    if (!model.visible) continue;

    model.position.x = enemy.pos[0];
    model.position.z = enemy.pos[2];
    model.position.y = 0;

    if (capturing) {
      ud.captureAge += dt;
      const t = Math.min(1, ud.captureAge / 0.35);
      model.scale.setScalar(Math.max(0.05, 1 - t * 0.85));
      ud.ring.visible = false;
      ud.shadowDisc.visible = false;
    } else if (enemy.dead) {
      playClip(model, 'death', 0.08);
      ud.ring.visible = false;
      ud.shadowDisc.visible = false;
    } else {
      model.scale.setScalar(1);
      const yaw = enemy.moving ? enemy.dir * 0.78 : 0;
      model.rotation.y = THREE.MathUtils.lerp(model.rotation.y, yaw, Math.min(1, dt * 10));
      const clipBusy = (ud.currentClip === 'hit' || ud.currentClip === 'fire') && ud.actions[ud.currentClip]?.isRunning();
      if (!clipBusy) {
        if (enemy.moving) {
          playClip(model, 'walk', 0.14);
          if (ud.actions.walk) ud.actions.walk.timeScale = enemy.pace / 1.05;
        } else {
          playClip(model, 'aim', 0.14);
        }
      }
      ud.ring.visible = true;
      ud.shadowDisc.visible = true;
      ud.ring.material.color.set(enemy.fireIn < 0.9 ? '#e86842' : '#d8b272');
      ud.ring.material.opacity = enemy.fireIn < 0.9 ? 0.78 : 0.28;
    }

    if (ud.mixer) ud.mixer.update(dt);

    const gun = ud.gun;
    gun.userData.flashLeft = Math.max(0, gun.userData.flashLeft - dt);
    gun.userData.flash.visible = gun.userData.flashLeft > 0 && !reducedMotion;
  }

  for (const item of [desktopGun, ...controllers.map(c => c.userData.gun)]) {
    if (!item) continue;
    item.userData.flashLeft = Math.max(0, item.userData.flashLeft - dt);
    item.userData.flash.visible = item.userData.flashLeft > 0 && !reducedMotion;
    item.userData.shutterLeft = Math.max(0, (item.userData.shutterLeft || 0) - dt);
    // Movable bolt & shutter feedback
    if (item.userData.bolt) {
      item.userData.bolt.position.z = item.userData.flashLeft > 0 ? 0.045 : 0;
    }
    if (item.userData.photo?.userData.shutter) {
      item.userData.photo.userData.shutter.position.y = item.userData.shutterLeft > 0 ? -0.004 : 0;
    }
  }

  if (!renderer.xr.isPresenting && game.phase !== 'ready') {
    // Keyboard 360° smooth look
    const turnSpeed = 1.65;
    if (lookKeys.left) lookYaw += turnSpeed * dt;
    if (lookKeys.right) lookYaw -= turnSpeed * dt;
    if (lookKeys.up) lookPitch = Math.min(1.05, lookPitch + 1.2 * dt);
    if (lookKeys.down) lookPitch = Math.max(-0.95, lookPitch - 1.2 * dt);
    applyDesktopLook();

    camera.position.y = THREE.MathUtils.lerp(camera.position.y, crouching ? 0.83 : 1.65, Math.min(1, dt * 18));
    const photo = game.equipment === 'camera';
    const recoil = desktopGun.userData.flashLeft > 0 ? 0.022 : 0;
    if (photo) {
      desktopGun.position.set(0.18 + pointer.x * 0.09, -0.145 + pointer.y * 0.06, -0.27);
      desktopGun.rotation.set(pointer.y * 0.10, -pointer.x * 0.12, 0);
    } else {
      desktopGun.position.set(0.21 + pointer.x * 0.10, -0.185 + pointer.y * 0.07, -0.34 + recoil);
      desktopGun.rotation.set(pointer.y * 0.11 - (game.reloadLeft > 0 ? 0.38 : 0), -pointer.x * 0.12, 0);
    }
  }

  if (game.phase !== 'paused') {
    for (let i = particles.length - 1; i >= 0; i--) {
      const particle = particles[i];
      particle.life -= dt;
      if (particle.print && !reducedMotion) {
        particle.mesh.position.y += dt * 0.32;
        particle.mesh.rotation.z = (1 - particle.life / particle.total) * 0.14;
      }
      if (particle.velocity) {
        particle.mesh.position.addScaledVector(particle.velocity, dt);
        particle.velocity.y -= dt * 6;
        particle.mesh.scale.multiplyScalar(1 - dt * 2.5);
      }
      if (particle.life <= 0) {
        scene.remove(particle.mesh);
        particles.splice(i, 1);
      }
    }
  }
}

function animate(timestamp) {
  const dt = lastTime ? Math.min(0.05, Math.max(0, (timestamp - lastTime) / 1000)) : 0.016;
  lastTime = timestamp;
  if (game.phase === 'ready') {
    if (!reducedMotion && assetsReady) {
      camera.position.x = -0.3 + Math.sin(timestamp * 0.00012) * 0.14;
      camera.lookAt(1.8, 1.85, -18);
    }
  } else {
    scene.updateMatrixWorld(true);
    if (renderer.xr.isPresenting) pollControllers();
    else if (desktopFiring) fire();
    const events = step(game, dt);
    for (const event of events) {
      if (event.kind === 'enemy-fire') enemyFire(event);
      if (event.kind === 'reloaded') sound('reload');
      if (event.kind === 'stage') {
        rig.position.z = STAGES[game.stage].z;
        lookYaw = 0;
        lookPitch = 0;
        applyDesktopLook();
        resetEnemies();
        toast(`${STAGES[game.stage].name} · 生命与弹药已补给`, 3);
        clearInputs();
        fadeInLeft = 0.6;
      }
      if (event.kind === 'transition') {
        clearInputs();
        toast('街区已清空 · 正在转移阵地', 2.2);
      }
    }
    if (game.phase !== 'paused') {
      messageLeft = Math.max(0, messageLeft - dt);
      hitLeft = Math.max(0, hitLeft - dt);
      hurtLeft = Math.max(0, hurtLeft - dt);
    }
    if (game.phase === 'playing') fadeInLeft = Math.max(0, fadeInLeft - dt);
    const fade = game.phase === 'transition' ?
      THREE.MathUtils.clamp((2.2 - game.transitionLeft) / 0.6, 0, 1) : fadeInLeft / 0.6;
    $('fade').style.opacity = fade;
    vrVeil.material.opacity = fade;
    vrVeil.visible = renderer.xr.isPresenting && fade > 0;
    $('hit-marker').style.opacity = hitLeft > 0 ? '1' : '0';
    $('damage-flash').style.opacity = String(hurtLeft / 0.45);
    if (renderer.xr.isPresenting && hurtLeft > 0 && fade === 0) {
      vrVeil.material.color.set('#8d3525');
      vrVeil.material.opacity = Math.min(0.12, hurtLeft * 0.3);
      vrVeil.visible = !reducedMotion;
    } else vrVeil.material.color.set('#081211');
    updateModels(game.phase === 'paused' ? 0 : dt);
    updatePhase();
    hudTime += dt;
    if (hudTime >= 0.1) { hudTime = 0; updateHUD(); }
  }
  renderer.render(scene, camera);
}

function showError(error, allowRetry = false) {
  console.error(error);
  const box = $('boot-error');
  box.hidden = false;
  box.textContent = `街区加载失败：${error.message || error}。请使用 npm start 启动后访问 http://localhost:5178。`;
  if (allowRetry) {
    const btn = document.createElement('button');
    btn.textContent = '重试加载';
    btn.style.cssText = 'margin-left:12px;padding:4px 10px;background:#c6a469;color:#14221e;border:0;cursor:pointer;';
    btn.onclick = () => location.reload();
    box.appendChild(btn);
  }
}

function buildFilmPrintMesh() {
  const film = createBoard(320, 400, 0.82, 1.025);
  const ink = film.ctx;
  // Aged ivory photographic paper border
  ink.fillStyle = '#e7dcc2';
  ink.fillRect(0, 0, 320, 400);
  ink.strokeStyle = '#c4b593';
  ink.lineWidth = 4;
  ink.strokeRect(4, 4, 312, 392);
  // Sepia silver-gelatin photo window with darkroom vignette
  const grad = ink.createRadialGradient(160, 155, 25, 160, 155, 150);
  grad.addColorStop(0, '#5a5040');
  grad.addColorStop(0.65, '#302b24');
  grad.addColorStop(1, '#191714');
  ink.fillStyle = grad;
  ink.fillRect(20, 20, 280, 276);
  // Silhouette impression inside captured plate
  ink.fillStyle = '#d4c49c';
  ink.globalAlpha = 0.22;
  ink.beginPath();
  ink.arc(160, 108, 34, 0, Math.PI * 2);
  ink.fill();
  ink.fillRect(112, 148, 96, 130);
  ink.globalAlpha = 1;
  ink.strokeStyle = '#a8966f';
  ink.lineWidth = 2;
  ink.strokeRect(28, 28, 264, 260);
  ink.fillStyle = '#dfd0a8';
  ink.font = 'bold 58px "Songti SC", "SimSun", serif';
  ink.textAlign = 'center';
  ink.fillText('收 影', 160, 176);
  ink.fillStyle = '#3c342a';
  ink.font = 'bold 24px "Songti SC", "SimSun", serif';
  ink.fillText('四 海 照 相 馆 · 沪', 160, 352);
  film.texture.needsUpdate = true;
  return film.mesh;
}

async function setup() {
  scene = new THREE.Scene();
  camera = new THREE.PerspectiveCamera(62, innerWidth / innerHeight, 0.04, 145);
  rig = new THREE.Group();
  rig.add(camera);
  scene.add(rig);
  renderer = new THREE.WebGLRenderer({ canvas: $('scene'), antialias: true, alpha: false, powerPreference: 'high-performance' });
  renderer.setPixelRatio(Math.min(devicePixelRatio, 1.5));
  renderer.setSize(innerWidth, innerHeight);
  renderer.outputColorSpace = THREE.SRGBColorSpace;
  renderer.toneMapping = THREE.ACESFilmicToneMapping;
  renderer.toneMappingExposure = 1.05;
  renderer.shadowMap.enabled = true;
  renderer.shadowMap.type = THREE.PCFSoftShadowMap;
  renderer.xr.enabled = true;
  renderer.xr.setReferenceSpaceType('local-floor');
  renderer.xr.setFramebufferScaleFactor(0.85);

  wrist = createBoard(768, 256, 0.31, 0.103);
  wrist.mesh.visible = false;
  filmPrint = buildFilmPrintMesh();

  vrPanel = createBoard(1024, 768, 1.52, 1.14);
  scene.add(vrPanel.mesh);
  vrPanel.mesh.visible = false;
  const buttonMat = new THREE.MeshBasicMaterial({ transparent: true, opacity: 0, depthWrite: false, side: THREE.DoubleSide });
  for (const [action, y, h] of [['continue', -0.196, 0.151], ['menu', -0.386, 0.13]]) {
    const button = new THREE.Mesh(new THREE.PlaneGeometry(1.1, h), buttonMat);
    button.position.set(0, y, 0.006);
    button.userData.action = action;
    vrPanel.mesh.add(button);
    vrButtons.push(button);
  }
  vrVeil = new THREE.Mesh(new THREE.SphereGeometry(0.1, 12, 8),
    new THREE.MeshBasicMaterial({ color: '#081211', transparent: true, opacity: 0, side: THREE.BackSide, depthTest: false, depthWrite: false }));
  vrVeil.frustumCulled = false;
  vrVeil.renderOrder = 100;
  camera.add(vrVeil);

  // Preload all GLB models and HDR lighting before enabling game start
  $('vr-note').textContent = '正在加载写实街区模型与光照环境…';
  await loadAssets(renderer, (done, total, label) => {
    $('vr-note').textContent = `正在加载写实资产 (${done}/${total})：${label}`;
  });
  assetsReady = true;

  world = buildWorld(scene);
  desktopGun = createHandheld();
  desktopGun.visible = false;
  camera.add(desktopGun);
  setupControllers();

  await menu();
  renderer.setAnimationLoop(animate);
  detectVR();
  navigator.xr?.addEventListener('devicechange', detectVR);

  $('desktop-start').addEventListener('click', begin);
  $('vr-start').addEventListener('click', enterVR);
  $('pause-button').addEventListener('click', pause);
  $('switch-item').addEventListener('click', () => { switchEquipment(); $('switch-item').blur(); });
  $('result-action').addEventListener('click', resultAction);
  $('menu-action').addEventListener('click', () => menu().catch(showError));

  const canvas = $('scene');
  canvas.addEventListener('pointermove', e => {
    if (lookDragging && game.phase === 'playing' && !renderer.xr.isPresenting) {
      const dx = e.clientX - dragLastX;
      const dy = e.clientY - dragLastY;
      dragLastX = e.clientX;
      dragLastY = e.clientY;
      lookYaw -= dx * 0.0045;
      lookPitch = THREE.MathUtils.clamp(lookPitch - dy * 0.0038, -0.95, 1.05);
      applyDesktopLook();
      return;
    }
    const rect = canvas.getBoundingClientRect();
    pointer.set((e.clientX - rect.left) / rect.width * 2 - 1, -((e.clientY - rect.top) / rect.height * 2 - 1));
    $('crosshair').style.left = `${e.clientX - rect.left}px`;
    $('crosshair').style.top = `${e.clientY - rect.top}px`;
  });
  canvas.addEventListener('pointerdown', e => {
    if (game.phase !== 'playing' || renderer.xr.isPresenting) return;
    if (e.button === 2 || e.button === 1) {
      lookDragging = true;
      dragLastX = e.clientX;
      dragLastY = e.clientY;
      canvas.setPointerCapture(e.pointerId);
      return;
    }
    if (e.button !== 0) return;
    initAudio();
    const rect = canvas.getBoundingClientRect();
    pointer.set((e.clientX - rect.left) / rect.width * 2 - 1, -((e.clientY - rect.top) / rect.height * 2 - 1));
    desktopFiring = game.equipment === 'gun';
    canvas.setPointerCapture(e.pointerId);
    fire();
  });
  const release = () => { desktopFiring = false; lookDragging = false; };
  canvas.addEventListener('pointerup', release);
  canvas.addEventListener('pointercancel', release);
  canvas.addEventListener('lostpointercapture', release);
  canvas.addEventListener('contextmenu', e => e.preventDefault());

  addEventListener('keydown', e => {
    if (renderer.xr.isPresenting || e.target.closest?.('input, textarea, [contenteditable="true"]')) return;
    if (e.code === 'KeyA' || e.code === 'ArrowLeft') lookKeys.left = true;
    if (e.code === 'KeyD' || e.code === 'ArrowRight') lookKeys.right = true;
    if (e.code === 'KeyW' || e.code === 'ArrowUp') lookKeys.up = true;
    if (e.code === 'KeyS' || e.code === 'ArrowDown') lookKeys.down = true;
    if (e.repeat) return;
    if (e.code === 'KeyC' && game.phase === 'playing') { lookYaw = 0; lookPitch = 0; applyDesktopLook(); }
    if (e.code === 'KeyR') requestReload();
    if (e.code === 'KeyE') switchEquipment();
    if (e.code === 'Escape' || e.code === 'KeyP') pause();
    if (e.code === 'Space' && game.phase === 'playing' && !e.target.closest?.('button, a')) {
      e.preventDefault(); crouching = true;
    }
  });
  addEventListener('keyup', e => {
    if (e.code === 'Space') crouching = false;
    if (e.code === 'KeyA' || e.code === 'ArrowLeft') lookKeys.left = false;
    if (e.code === 'KeyD' || e.code === 'ArrowRight') lookKeys.right = false;
    if (e.code === 'KeyW' || e.code === 'ArrowUp') lookKeys.up = false;
    if (e.code === 'KeyS' || e.code === 'ArrowDown') lookKeys.down = false;
  });
  addEventListener('blur', () => { clearInputs(); if (game.phase === 'playing' && !renderer.xr.isPresenting) pause(); });
  document.addEventListener('visibilitychange', () => {
    if (document.hidden) {
      clearInputs();
      if (game.phase === 'playing') pause();
    }
  });
  addEventListener('resize', () => {
    camera.aspect = innerWidth / innerHeight;
    camera.updateProjectionMatrix();
    if (!renderer.xr.isPresenting) renderer.setSize(innerWidth, innerHeight);
  });

  window.SHANGHAI_VR = {
    snapshot: () => ({
      ...stats(), phase: game.phase, stage: game.stage, health: game.health,
      ammo: game.ammo, reserve: game.reserve, reloadLeft: game.reloadLeft,
      equipment: game.equipment, photoLeft: game.photoLeft,
      elapsed: game.elapsed, xr: renderer.xr.isPresenting, assetsReady,
      lookYaw, lookPitch,
      views: renderer.xr.isPresenting ? renderer.xr.getCamera().cameras.map(view => ({
        position: new THREE.Vector3().setFromMatrixPosition(view.matrix).applyMatrix4(rig.matrixWorld).toArray(),
        viewport: view.viewport.toArray(),
      })) : [],
      panel: vrPanel.mesh.visible ? {
        buttons: vrButtons.map(button => ({
          action: button.userData.action,
          position: button.getWorldPosition(new THREE.Vector3()).toArray(),
        })),
      } : null,
      inputs: controllers.filter(c => c.userData.source).map(c => ({
        handedness: c.userData.source.handedness,
        profiles: c.userData.source.profiles,
        buttons: c.userData.source.gamepad?.buttons.map(b => ({ pressed: b.pressed, value: b.value })),
      })),
      calls: renderer.info.render.calls, triangles: renderer.info.render.triangles,
      geometries: renderer.info.memory.geometries, textures: renderer.info.memory.textures,
      head: currentHead().toArray(),
      enemies: game.enemies.map(enemy => {
        const model = enemies.get(enemy.id);
        const point = new THREE.Vector3(enemy.pos[0], enemy.pos[1] + 1.56, enemy.pos[2]);
        point.project(camera);
        return {
          id: enemy.id, active: enemy.active, dead: enemy.dead, captured: enemy.captured,
          moving: enemy.moving, hp: enemy.hp, clip: model?.userData.currentClip || '',
          position: [enemy.pos[0], enemy.pos[1] + 1.56, enemy.pos[2]],
          screen: [(point.x * 0.5 + 0.5) * innerWidth, (-point.y * 0.5 + 0.5) * innerHeight],
        };
      }),
    }),
    // Read/inspect helper for automated review captures (does not alter gameplay rules)
    inspect: {
      setLook: (yaw, pitch = 0) => { lookYaw = yaw; lookPitch = pitch; applyDesktopLook(); },
      setStageZ: idx => { if (STAGES[idx]) { rig.position.z = STAGES[idx].z; } },
      setCameraLocal: (x, y, z, rx = 0, ry = 0) => {
        camera.position.set(x, y, z);
        lookYaw = ry;
        lookPitch = rx;
        applyDesktopLook();
      },
      equip: id => switchEquipment(id),
    },
  };
}

setup().catch(error => showError(error, true));
