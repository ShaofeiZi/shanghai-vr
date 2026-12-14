import * as THREE from './vendor/three.module.js';
import { GLTFLoader } from './vendor/GLTFLoader.js';
import { HDRLoader } from './vendor/HDRLoader.js';
import * as SkeletonUtils from './vendor/SkeletonUtils.js';

export const sharedSphere = new THREE.SphereGeometry(1, 10, 7);

const ASSET_FILES = {
  streetKit: './assets/models/environment/street-kit.glb',
  streetSurface: './assets/models/environment/street-surface.glb',
  soldier: './assets/models/characters/soldier.glb',
  officer: './assets/models/characters/officer.glb',
  playerHands: './assets/models/characters/player-hands.glb',
  smg: './assets/models/items/smg.glb',
  foldingCamera: './assets/models/items/folding-camera.glb',
  woodCrate: './assets/models/props/wood-crate.glb',
  car1930: './assets/models/props/car-1930.glb',
  shopSigns: './assets/models/props/shop-signs.glb',
  streetLamp: './assets/models/props/street-lamp.glb',
  awning: './assets/models/props/awning.glb',
  lantern: './assets/models/props/lantern.glb',
  streetClutter: './assets/models/props/street-clutter.glb',
  utilityKit: './assets/models/props/utility-kit.glb',
};
const HDR_FILE = './assets/lighting/overcast-street.hdr';

const cache = {
  loaded: false,
  gltfs: {},
  envMap: null,
  skyTexture: null,
};

function tuneMaterials(root) {
  root.traverse(obj => {
    if (!obj.isMesh) return;
    obj.castShadow = false;
    obj.receiveShadow = true;
    const mats = Array.isArray(obj.material) ? obj.material : [obj.material];
    for (const mat of mats) {
      if (!mat) continue;
      if (mat.map) mat.map.anisotropy = 4;
      if (mat.normalMap) mat.normalMap.anisotropy = 4;
      if (mat.roughnessMap) mat.roughnessMap.anisotropy = 4;
      mat.envMapIntensity = mat.metalness > 0.5 ? 1.15 : 0.85;
    }
  });
}

export async function loadAssets(renderer, onProgress = null) {
  if (cache.loaded) return cache;
  const gltfLoader = new GLTFLoader();
  const hdrLoader = new HDRLoader();
  const entries = Object.entries(ASSET_FILES);
  const total = entries.length + 1;
  let done = 0;

  const report = label => {
    done++;
    onProgress?.(done, total, label);
  };

  // Load HDR environment first
  try {
    const hdrTex = await hdrLoader.loadAsync(HDR_FILE);
    hdrTex.mapping = THREE.EquirectangularReflectionMapping;
    const pmrem = new THREE.PMREMGenerator(renderer);
    pmrem.compileEquirectangularShader();
    cache.envMap = pmrem.fromEquirectangular(hdrTex).texture;
    cache.skyTexture = hdrTex;
    pmrem.dispose();
    report('阴天光照环境');
  } catch (err) {
    throw new Error(`光照环境加载失败 (${HDR_FILE}): ${err?.message || err}`);
  }

  // Load all GLB models concurrently in small batches
  await Promise.all(entries.map(async ([key, url]) => {
    try {
      const gltf = await gltfLoader.loadAsync(url);
      tuneMaterials(gltf.scene);
      cache.gltfs[key] = gltf;
      report(key);
    } catch (err) {
      throw new Error(`模型加载失败 (${url}): ${err?.message || err}`);
    }
  }));

  cache.loaded = true;
  return cache;
}

export function getAssetCache() {
  return cache;
}

export function createBoard(width = 768, height = 384, worldWidth = 1.3, worldHeight = 0.65) {
  const canvas = document.createElement('canvas');
  canvas.width = width;
  canvas.height = height;
  const texture = new THREE.CanvasTexture(canvas);
  texture.colorSpace = THREE.SRGBColorSpace;
  texture.minFilter = THREE.LinearFilter;
  texture.generateMipmaps = false;
  const mesh = new THREE.Mesh(
    new THREE.PlaneGeometry(worldWidth, worldHeight),
    new THREE.MeshBasicMaterial({ map: texture, transparent: true, side: THREE.DoubleSide, depthWrite: false }),
  );
  return { canvas, ctx: canvas.getContext('2d'), texture, mesh };
}

function cloneNamed(gltf, nodeName) {
  const src = nodeName ? gltf.scene.getObjectByName(nodeName) : gltf.scene;
  if (!src) throw new Error(`模型缺少节点: ${nodeName}`);
  const obj = src.clone(true);
  obj.position.set(0, 0, 0);
  obj.rotation.set(0, 0, 0);
  obj.scale.set(1, 1, 1);
  return obj;
}

function addOverheadWires(scene, zList) {
  const wireMat = new THREE.LineBasicMaterial({ color: '#1e2428', transparent: true, opacity: 0.72 });
  for (let i = 0; i < zList.length - 1; i++) {
    const z0 = zList[i], z1 = zList[i + 1];
    for (const side of [-1, 1]) {
      for (const dy of [0, 0.28]) {
        const pts = [];
        for (let k = 0; k <= 8; k++) {
          const t = k / 8;
          const sag = Math.sin(t * Math.PI) * 0.42;
          pts.push(new THREE.Vector3(side * 4.85, 7.65 + dy - sag, THREE.MathUtils.lerp(z0, z1, t)));
        }
        scene.add(new THREE.Line(new THREE.BufferGeometry().setFromPoints(pts), wireMat));
      }
    }
    // Occasional cross-street overhead tram wire
    if (i % 2 === 0) {
      const zMid = (z0 + z1) * 0.5;
      const pts = [];
      for (let k = 0; k <= 8; k++) {
        const t = k / 8;
        const sag = Math.sin(t * Math.PI) * 0.25;
        pts.push(new THREE.Vector3(THREE.MathUtils.lerp(-5.4, 5.4, t), 6.2 - sag, zMid));
      }
      scene.add(new THREE.Line(new THREE.BufferGeometry().setFromPoints(pts), wireMat));
    }
  }
}

export function buildWorld(scene) {
  if (!cache.loaded) throw new Error('资产尚未预加载完成');

  // 1930s rain-after-overcast Shanghai sky, IBL environment & cool atmospheric haze
  scene.environment = cache.envMap;
  scene.background = cache.skyTexture;
  scene.backgroundBlurriness = 0.08;
  scene.backgroundIntensity = 0.85;
  scene.fog = new THREE.FogExp2('#6d7a82', 0.0115);

  // Overcast soft skylight + controlled directional key light with shadows
  const hemi = new THREE.HemisphereLight('#c4d3de', '#3b4042', 0.78);
  scene.add(hemi);

  const sun = new THREE.DirectionalLight('#eef4f8', 1.85);
  sun.position.set(-14, 26, 12);
  sun.castShadow = true;
  sun.shadow.mapSize.set(2048, 2048);
  sun.shadow.camera.near = 2;
  sun.shadow.camera.far = 95;
  sun.shadow.camera.left = -22;
  sun.shadow.camera.right = 22;
  sun.shadow.camera.top = 28;
  sun.shadow.camera.bottom = -64;
  sun.shadow.bias = -0.0005;
  scene.add(sun);

  // Subtle warm practical street-lamp accent lights (sparse for VR performance)
  const warmPositions = [
    [-4.1, 4.1, 2.0], [4.1, 4.1, -10.0],
    [-4.1, 4.1, -24.0], [4.1, 4.1, -38.0],
    [-4.1, 4.1, -54.0], [4.1, 4.1, 14.0],
  ];
  for (const [lx, ly, lz] of warmPositions) {
    const pt = new THREE.PointLight('#ffbd72', 4.5, 16, 1.7);
    pt.position.set(lx, ly, lz);
    scene.add(pt);
  }

  const kit = cache.gltfs.streetKit;
  const surf = cache.gltfs.streetSurface;
  const signsGltf = cache.gltfs.shopSigns;
  const lampGltf = cache.gltfs.streetLamp;
  const awningGltf = cache.gltfs.awning;
  const lanternGltf = cache.gltfs.lantern;
  const clutterGltf = cache.gltfs.streetClutter;
  const utilityGltf = cache.gltfs.utilityKit;

  // Dedicated invisible simplified collision proxies (never mix decorative geometry into blockers)
  const blockers = [];
  const proxyMat = new THREE.MeshBasicMaterial({ visible: false });
  const addBlocker = (cx, cy, cz, sx, sy, sz, ry = 0) => {
    const m = new THREE.Mesh(new THREE.BoxGeometry(sx, sy, sz), proxyMat);
    m.position.set(cx, cy, cz);
    m.rotation.y = ry;
    m.updateMatrixWorld(true);
    scene.add(m);
    blockers.push(m);
    return m;
  };

  // 1. Roadway & sidewalks extending from z=+30 (behind player) to z=-82 (distant skyline)
  for (let i = 0; i < 8; i++) {
    const seg = surf.scene.clone(true);
    seg.position.set(0, 0, 26 - i * 16);
    scene.add(seg);
  }
  // Cross-street roadway at Stage 3 (十字街口 z = -56) for true 360° intersection depth
  for (const cx of [-18, 18]) {
    const cross = surf.scene.clone(true);
    cross.rotation.y = Math.PI * 0.5;
    cross.position.set(cx, -0.008, -56);
    scene.add(cross);
  }
  // Side-alley road strips at Stage 2 (z = -24)
  for (const cx of [-14, 14]) {
    const alley = surf.scene.clone(true);
    alley.rotation.y = Math.PI * 0.5;
    alley.scale.set(0.55, 1, 0.85);
    alley.position.set(cx, -0.01, -24);
    scene.add(alley);
  }

  // 2. Main street facades on BOTH sides, from z = +26 (behind Stage 1) to z = -74
  //    Leave real architectural openings at z = -24 (Stage 2 side alley) and z = -56 (Stage 3 crossroads)
  const bayTypes = ['ShikumenBay_Grey', 'ShikumenBay_Red', 'ShikumenBay_Plaster'];
  const bayZs = [24, 11.4, -1.2, -13.8, -34.2, -46.8, -66.5];
  let signIdx = 0;
  for (const side of [-1, 1]) {
    for (let i = 0; i < bayZs.length; i++) {
      const z = bayZs[i];
      const bType = bayTypes[(i + (side === 1 ? 1 : 0)) % bayTypes.length];
      const bay = cloneNamed(kit, bType);
      // Front facade of ShikumenBay is at +Z (+3.1m from center); rotate to face street center (x=0)
      bay.rotation.y = side === -1 ? Math.PI * 0.5 : -Math.PI * 0.5;
      bay.position.set(side * 8.95, 0, z);
      bay.traverse(o => { if (o.isMesh) o.castShadow = Math.abs(z) < 35; });
      scene.add(bay);
      // Simplified building wall blocker (front face sits at x = ±5.85)
      addBlocker(side * 8.95, 4.8, z, 6.2, 9.6, 12.4);

      // Shop sign mounted above ground floor
      const signNode = cloneNamed(signsGltf, `Sign_${signIdx % 8}`);
      signIdx++;
      signNode.rotation.y = side === -1 ? Math.PI * 0.5 : -Math.PI * 0.5;
      signNode.position.set(side * 5.62, 3.22, z + (i % 2 === 0 ? 4.1 : -4.1));
      scene.add(signNode);

      // Fabric awnings on flanking shopfronts
      for (const dz of [-4.1, 4.1]) {
        if ((i + (dz > 0 ? 1 : 0)) % 2 === 0) {
          const aw = cloneNamed(awningGltf, 'Awning_Root');
          aw.rotation.y = side === -1 ? Math.PI * 0.5 : -Math.PI * 0.5;
          aw.position.set(side * 5.82, 2.86, z + dz);
          scene.add(aw);
        }
      }

      // Red paper lantern accents near doorways (restrained, realistic placement)
      if (i >= 1 && i <= 5) {
        const lan = cloneNamed(lanternGltf, 'Lantern_Root');
        lan.rotation.y = side === -1 ? Math.PI * 0.5 : -Math.PI * 0.5;
        lan.position.set(side * 5.82, 3.15, z + (side === -1 ? -2.0 : 2.0));
        scene.add(lan);
      }

      // P1 Architectural utilities: drainpipes, 2nd-floor iron balconies, roof chimneys
      const pipe = cloneNamed(utilityGltf, 'DrainPipe');
      pipe.position.set(side * 5.74, 0, z + 5.8);
      scene.add(pipe);

      if (i % 2 === 0) {
        const bal = cloneNamed(utilityGltf, 'IronBalcony');
        bal.rotation.y = side === -1 ? Math.PI * 0.5 : -Math.PI * 0.5;
        bal.position.set(side * 5.82, 3.55, z);
        scene.add(bal);
      }
      const chim = cloneNamed(utilityGltf, 'BrickChimney');
      chim.position.set(side * 9.8, 9.2, z + 2.2);
      scene.add(chim);
    }

    // 90° Corner buildings flanking the Stage 3 crossroads (z = -56) and Stage 2 alley (z = -24)
    for (const [cz, rot] of [[-24, 0], [-56, Math.PI * 0.5]]) {
      const corner = cloneNamed(kit, 'CornerBuilding');
      corner.position.set(side * 12.6, 0, cz - 5.2);
      corner.rotation.y = rot;
      scene.add(corner);
    }
    // Cross-street continuation buildings at Stage 3 (left & right wings at z = -56 ± 9)
    for (const cx of [side * 19.5, side * 32.0]) {
      for (const czSide of [-1, 1]) {
        const wing = cloneNamed(kit, czSide > 0 ? 'ShikumenBay_Grey' : 'ShikumenBay_Red');
        wing.position.set(cx, 0, -56 + czSide * 9.0);
        wing.rotation.y = czSide > 0 ? Math.PI : 0;
        scene.add(wing);
      }
    }
  }

  // 3. Rear closure behind Stage 1 (z = +32) & Distant Bund Clock Tower ahead (z = -84)
  //    Ensures turning 180° behind the player reveals a full 1930s Shanghai lane, never empty void
  const rearArch = cloneNamed(kit, 'Archway_Gate');
  rearArch.position.set(0, 0, 14.5);
  scene.add(rearArch);
  const rearSign = cloneNamed(signsGltf, 'Sign_5'); // 四海照相 / 弄堂口
  rearSign.position.set(0, 5.38, 14.02);
  rearSign.rotation.y = Math.PI;
  scene.add(rearSign);

  const rearEnd = cloneNamed(kit, 'ShikumenBay_Red');
  rearEnd.position.set(-2.2, 0, 33.5);
  rearEnd.rotation.y = Math.PI;
  scene.add(rearEnd);
  const rearCorner = cloneNamed(kit, 'CornerBuilding');
  rearCorner.position.set(8.2, 0, 32.5);
  rearCorner.rotation.y = -0.35;
  scene.add(rearCorner);

  // Mid-street "永安里" archway at z = -32
  const midArch = cloneNamed(kit, 'Archway_Gate');
  midArch.position.set(0, 0, -32);
  scene.add(midArch);
  const yongAnSign = cloneNamed(signsGltf, 'Sign_6'); // 永 安 里
  yongAnSign.position.set(0, 5.38, -31.52);
  scene.add(yongAnSign);
  for (const sx of [-5.25, 5.25]) addBlocker(sx, 2.7, -32, 0.9, 5.4, 0.9);

  // Distant Clock Tower skyline landmark at z = -82
  const tower = cloneNamed(kit, 'Landmark_ClockTower');
  tower.position.set(1.2, 0, -82);
  scene.add(tower);

  // 4. Cast-iron vintage street lamps + wooden utility poles & overhead wires
  const poleZs = [20, 4, -12, -28, -44, -62];
  for (const lz of poleZs) {
    for (const side of [-1, 1]) {
      const lamp = cloneNamed(lampGltf, 'StreetLamp_Root');
      lamp.position.set(side * 5.28, 0.14, lz);
      lamp.rotation.y = side === -1 ? 0 : Math.PI;
      scene.add(lamp);
    }
    const pole = cloneNamed(utilityGltf, 'UtilityPole');
    pole.position.set(-5.35, 0.14, lz - 6);
    scene.add(pole);
  }
  addOverheadWires(scene, poleZs);

  // 5. Player Cover Crates (exact 2.10 x 1.14 x 0.66 m at z = 4.8 / -19.2 / -43.2)
  for (const z of [4.8, -19.2, -43.2]) {
    const crate = cache.gltfs.woodCrate.scene.clone(true);
    crate.position.set(0, 0, z);
    crate.traverse(o => { if (o.isMesh) { o.castShadow = true; o.receiveShadow = true; } });
    scene.add(crate);
    addBlocker(0, 0.57, z, 2.10, 1.14, 0.66);
  }

  // 6. 1930s Vintage Sedans (visual GLB + accurate two-part blocker proxies)
  for (const [x, z, yaw] of [[3.3, -5.7, -0.14], [-3.5, -31.0, 0.12], [3.2, 18.5, 2.95]]) {
    const car = cache.gltfs.car1930.scene.clone(true);
    car.position.set(x, 0, z);
    car.rotation.y = yaw;
    car.traverse(o => { if (o.isMesh) { o.castShadow = true; o.receiveShadow = true; } });
    scene.add(car);
    // Lower body + greenhouse blockers (skip rear decorative car at z=18.5 or include it too)
    addBlocker(x, 0.55, z, 1.72, 1.05, 4.0, yaw);
    addBlocker(x, 1.30, z - Math.cos(yaw) * 0.25, 1.38, 0.55, 1.95, yaw);
  }

  // 7. Street-side clutter (barrels, benches, sack piles, small crates) with blockers for large stacks
  const clutterSpots = [
    ['SmallCrate', -4.2, -6.2, 0.15, true],
    ['WoodBarrel', -3.55, -5.8, 0.0, false],
    ['SackPile', -4.1, -5.1, 0.5, false],
    ['WoodBench', 4.6, 1.8, Math.PI * 0.5, false],
    ['SmallCrate', 4.1, -17.8, -0.2, true],
    ['WoodBarrel', 4.4, -16.8, 0.0, false],
    ['SackPile', -4.2, -41.8, 0.3, false],
    ['SmallCrate', -4.1, -42.6, 0.1, true],
    ['WoodBarrel', 4.3, 9.8, 0.0, false],
    ['WoodBench', -4.6, 10.5, Math.PI * 0.5, false],
  ];
  for (const [nodeName, cx, cz, ry, isSolid] of clutterSpots) {
    const item = cloneNamed(clutterGltf, nodeName);
    item.position.set(cx, 0.02, cz);
    item.rotation.y = ry;
    item.traverse(o => { if (o.isMesh) o.castShadow = true; });
    scene.add(item);
    if (isSolid) addBlocker(cx, 0.45, cz, 0.85, 0.88, 0.82, ry);
  }

  // Subtle post-rain drifting mist motes
  const dustPositions = new Float32Array(120 * 3);
  for (let i = 0; i < 120; i++) {
    dustPositions[i * 3] = Math.sin(i * 17.37) * 5.2;
    dustPositions[i * 3 + 1] = 0.5 + ((i * 7.31) % 5.5);
    dustPositions[i * 3 + 2] = 22 - ((i * 13.17) % 100);
  }
  const dustGeo = new THREE.BufferGeometry();
  dustGeo.setAttribute('position', new THREE.BufferAttribute(dustPositions, 3));
  scene.add(new THREE.Points(
    dustGeo,
    new THREE.PointsMaterial({ color: '#cfd8dc', size: 0.028, transparent: true, opacity: 0.32, depthWrite: false }),
  ));

  return { blockers };
}

function createMuzzleFlashMesh() {
  const group = new THREE.Group();
  const mat = new THREE.MeshBasicMaterial({
    color: '#ffe09a',
    transparent: true,
    opacity: 0.92,
    side: THREE.DoubleSide,
    depthWrite: false,
    blending: THREE.AdditiveBlending,
  });
  const cone = new THREE.Mesh(new THREE.ConeGeometry(0.055, 0.18, 6), mat);
  cone.rotation.x = -Math.PI * 0.5;
  cone.position.z = -0.06;
  const star = new THREE.Mesh(new THREE.PlaneGeometry(0.14, 0.14), mat);
  star.position.z = -0.01;
  group.add(cone, star);
  group.visible = false;
  // Expose geometry/material for cleanup compatibility
  group.geometry = cone.geometry;
  group.material = mat;
  return group;
}

export function createGun() {
  const root = new THREE.Group();
  const smg = cache.gltfs.smg.scene.clone(true);
  root.add(smg);

  // Attach first-person hand gripping the SMG
  const hand = cloneNamed(cache.gltfs.playerHands, 'RightHand_GunPose');
  root.add(hand);

  const muzzle = smg.getObjectByName('MuzzlePoint') || new THREE.Object3D();
  if (!muzzle.parent) {
    muzzle.position.set(0, 0.046, -0.615);
    root.add(muzzle);
  }
  const flash = createMuzzleFlashMesh();
  muzzle.add(flash);

  const bolt = smg.getObjectByName('BoltHandle');
  const mag = smg.getObjectByName('DrumMagazine');
  root.userData = { muzzle, flash, flashLeft: 0, bolt, mag };
  return root;
}

export function createPhotoCamera() {
  const root = new THREE.Group();
  const cam = cache.gltfs.foldingCamera.scene.clone(true);
  root.add(cam);

  // Attach first-person hand cradling the camera
  const hand = cloneNamed(cache.gltfs.playerHands, 'RightHand_CameraPose');
  root.add(hand);

  const lens = cam.getObjectByName('LensPoint') || new THREE.Object3D();
  const shutter = cam.getObjectByName('ShutterButton');
  root.userData = { lens, shutter };
  return root;
}

export function createSoldier(enemy) {
  const gltf = enemy.officer ? cache.gltfs.officer : cache.gltfs.soldier;
  const root = new THREE.Group();
  root.position.set(...enemy.pos);
  root.visible = false;

  // Proper skeleton-aware clone so each enemy animates independently while sharing textures/materials
  const character = SkeletonUtils.clone(gltf.scene);
  character.traverse(o => {
    if (o.isMesh) {
      o.castShadow = true;
      o.receiveShadow = true;
      o.frustumCulled = false; // SkinnedMesh safety across animations
    }
  });
  root.add(character);

  // AnimationMixer & action table (all clips run in-place; simulation drives world pos)
  const mixer = new THREE.AnimationMixer(character);
  const actions = {};
  for (const clip of gltf.animations) {
    const action = mixer.clipAction(clip);
    if (clip.name === 'death' || clip.name === 'capture' || clip.name === 'hit' || clip.name === 'fire') {
      action.setLoop(THREE.LoopOnce, 1);
      action.clampWhenFinished = (clip.name === 'death' || clip.name === 'capture');
    }
    actions[clip.name] = action;
  }
  if (actions.idle) actions.idle.play();

  // Bone-attached invisible hit proxies for accurate headshot vs body hit detection
  const hitProxyMat = new THREE.MeshBasicMaterial({ visible: false });
  const headGeo = new THREE.SphereGeometry(0.165, 8, 6);
  const torsoGeo = new THREE.BoxGeometry(0.44, 0.72, 0.30);
  const legsGeo = new THREE.BoxGeometry(0.38, 0.78, 0.28);

  const headProxy = new THREE.Mesh(headGeo, hitProxyMat);
  headProxy.userData = { enemyId: enemy.id, headshot: true };
  const headAnchor = character.getObjectByName('HeadHitAnchor') || character.getObjectByName('Head');
  if (headAnchor) headAnchor.add(headProxy);
  else { headProxy.position.set(0, 1.62, 0); root.add(headProxy); }

  const torsoProxy = new THREE.Mesh(torsoGeo, hitProxyMat);
  torsoProxy.userData = { enemyId: enemy.id, headshot: false };
  const torsoAnchor = character.getObjectByName('TorsoHitAnchor') || character.getObjectByName('Chest');
  if (torsoAnchor) torsoAnchor.add(torsoProxy);
  else { torsoProxy.position.set(0, 1.18, 0); root.add(torsoProxy); }

  const legsProxy = new THREE.Mesh(legsGeo, hitProxyMat);
  legsProxy.position.set(0, -0.46, 0);
  legsProxy.userData = { enemyId: enemy.id, headshot: false };
  const hipsBone = character.getObjectByName('Hips');
  if (hipsBone) hipsBone.add(legsProxy);
  else { legsProxy.position.set(0, 0.45, 0); root.add(legsProxy); }

  // Muzzle mount & flash directly on enemy's bone-attached weapon
  const muzzle = character.getObjectByName('MuzzlePoint') || new THREE.Object3D();
  if (!muzzle.parent) {
    muzzle.position.set(-0.18, 1.25, 0.55);
    root.add(muzzle);
  }
  const flash = createMuzzleFlashMesh();
  flash.rotation.y = Math.PI; // Enemy gun points +Z
  muzzle.add(flash);

  // Subtle restrained warning ring around head/shoulders (keeps gameplay readability without arcade clutter)
  const ring = new THREE.Mesh(
    new THREE.TorusGeometry(0.32, 0.015, 6, 24),
    new THREE.MeshBasicMaterial({ color: '#e6b873', transparent: true, opacity: 0.42, depthWrite: false }),
  );
  ring.position.set(0, 1.38, 0.04);
  root.add(ring);

  // Subtle ground contact shadow disc under feet so enemy always feels grounded
  const shadowDisc = new THREE.Mesh(
    new THREE.CircleGeometry(0.34, 18),
    new THREE.MeshBasicMaterial({ color: '#0a0e10', transparent: true, opacity: 0.42, depthWrite: false }),
  );
  shadowDisc.rotation.x = -Math.PI * 0.5;
  shadowDisc.position.y = 0.012;
  root.add(shadowDisc);

  root.userData = {
    character,
    mixer,
    actions,
    currentClip: 'idle',
    hitProxies: [headProxy, torsoProxy, legsProxy],
    proxyGeos: [headGeo, torsoGeo, legsGeo],
    proxyMat: hitProxyMat,
    gun: { userData: { muzzle, flash, flashLeft: 0 } },
    ring,
    shadowDisc,
    legs: [],
    lastHp: enemy.hp,
    captureAge: 0,
  };
  return root;
}
