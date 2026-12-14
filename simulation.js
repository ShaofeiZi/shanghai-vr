export const STAGES = [
  { name: '弄堂口', label: '第一街区', count: 5, z: 6 },
  { name: '永安街', label: '第二街区', count: 7, z: -18 },
  { name: '十字街口', label: '第三街区', count: 9, z: -42 },
];
export const MAGAZINE = 24;
export const EQUIPMENT = { gun: '冲锋枪', camera: '收影相机' };
export const PHOTO_DELAY = 1.4;
export const isPresent = e => e.active && !e.dead && !e.captured;

function random(seed) {
  let value = seed >>> 0;
  return () => {
    value += 0x6D2B79F5;
    let t = Math.imul(value ^ (value >>> 15), 1 | value);
    t ^= t + Math.imul(t ^ (t >>> 7), 61 | t);
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

function makeEnemies(stage, seed) {
  const rng = random(seed + stage * 137);
  const street = STAGES[stage];
  // 每条路线有独立纵深。横向折返点在中央街面内，避开两侧的道具。
  const depths = [9, 13.2, 16.2, 10.4, 14.7, 18.8, 7.5, 12, 17.5];
  return Array.from({ length: street.count }, (_, i) => {
    const officer = stage === 2 && i === street.count - 1;
    const dir = (stage + i) % 2 ? -1 : 1;
    const limit = 1.35 + (i % 3) * 0.18;
    return {
      id: `${stage}-${i}`,
      pos: [-dir * limit, 0, street.z - depths[i]],
      dir, limit, pace: 0.94 + stage * 0.13 + (i % 3) * 0.11, walked: 0,
      hp: officer ? 4 : 2,
      officer,
      spawnAt: 1.4 + i * 1.55,
      active: false,
      dead: false, captured: false, moving: false,
      age: 0,
      deathAge: 0,
      fireIn: 3.5 + rng() * 1.7,
      interval: 3.1 + rng() * 1.9,
    };
  });
}

export function createGame(seed = 1937) {
  return {
    seed, phase: 'ready', stage: 0, stageTime: 0, elapsed: 0,
    health: 100, ammo: MAGAZINE, reserve: 144, equipment: 'gun',
    photos: 0, captures: 0, photoLeft: 0,
    score: 0, shots: 0, hits: 0, kills: 0, headshots: 0,
    combo: 0, comboAt: -10, cooldown: 0, reloadLeft: 0, transitionLeft: 0,
    enemies: makeEnemies(0, seed),
  };
}

export function startGame(game) {
  if (game.phase === 'ready') game.phase = 'playing';
}

export function togglePause(game) {
  if (game.phase === 'playing') game.phase = 'paused';
  else if (game.phase === 'paused') game.phase = 'playing';
}

export function equip(game, id = game.equipment === 'gun' ? 'camera' : 'gun') {
  if (game.phase !== 'playing' || !Object.hasOwn(EQUIPMENT, id) || id === game.equipment) return false;
  game.equipment = id;
  game.reloadLeft = 0;
  return true;
}

export function takePhoto(game, id) {
  if (game.phase !== 'playing' || game.equipment !== 'camera' || game.photoLeft > 0) return null;
  game.photos++;
  game.photoLeft = PHOTO_DELAY;
  const enemy = game.enemies.find(e => e.id === id && isPresent(e));
  if (!enemy) return { captured: false };
  enemy.captured = true;
  enemy.moving = false;
  game.captures++;
  game.score += 120;
  return { captured: true };
}

export function reload(game) {
  if (game.phase !== 'playing' || game.equipment !== 'gun' || game.reloadLeft > 0 ||
      game.ammo === MAGAZINE || game.reserve <= 0) return false;
  game.reloadLeft = 1.25;
  return true;
}

export function damage(game, amount) {
  if (game.phase !== 'playing') return false;
  game.health = Math.max(0, game.health - amount);
  if (game.health === 0) game.phase = 'lost';
  return true;
}

export function shoot(game, hit = null) {
  if (game.phase !== 'playing' || game.equipment !== 'gun' || game.cooldown > 0 || game.reloadLeft > 0) return null;
  if (game.ammo <= 0) {
    return { kind: reload(game) ? 'reload' : 'empty' };
  }
  game.ammo--;
  game.shots++;
  game.cooldown = 0.13;
  const enemy = hit && game.enemies.find(e => e.id === hit.id && isPresent(e));
  const event = { kind: 'shot', hit: false, killed: false, headshot: false };
  if (enemy) {
    game.hits++;
    event.hit = true;
    event.id = enemy.id;
    event.headshot = Boolean(hit.headshot);
    enemy.hp = Math.max(0, enemy.hp - (event.headshot ? 2 : 1));
    if (enemy.hp === 0) {
      enemy.dead = true;
      enemy.moving = false;
      event.killed = true;
      game.kills++;
      game.combo = game.elapsed - game.comboAt < 3 ? Math.min(5, game.combo + 1) : 1;
      game.comboAt = game.elapsed;
      if (event.headshot) game.headshots++;
      game.score += (event.headshot ? 180 : 100) + (game.combo - 1) * 25;
    } else {
      game.score += 20;
    }
  }
  return event;
}

export function step(game, delta) {
  const dt = Math.max(0, Math.min(delta, 0.05));
  const events = [];
  if (game.phase === 'transition') {
    game.transitionLeft = Math.max(0, game.transitionLeft - dt);
    if (game.transitionLeft === 0) {
      game.stage++;
      game.enemies = makeEnemies(game.stage, game.seed);
      game.stageTime = 0;
      game.health = Math.min(100, game.health + 20);
      game.reserve += 36;
      game.ammo = MAGAZINE;
      game.reloadLeft = 0;
      game.cooldown = 0;
      game.photoLeft = 0;
      game.phase = 'playing';
      events.push({ kind: 'stage' });
    }
    return events;
  }
  if (game.phase !== 'playing') return events;
  game.elapsed += dt;
  game.stageTime += dt;
  game.cooldown = Math.max(0, game.cooldown - dt);
  game.photoLeft = Math.max(0, game.photoLeft - dt);
  if (game.elapsed - game.comboAt > 3) game.combo = 0;
  if (game.reloadLeft > 0) {
    game.reloadLeft = Math.max(0, game.reloadLeft - dt);
    if (game.reloadLeft === 0) {
      const amount = Math.min(MAGAZINE - game.ammo, game.reserve);
      game.ammo += amount;
      game.reserve -= amount;
      events.push({ kind: 'reloaded' });
    }
  }
  for (const enemy of game.enemies) {
    if (enemy.dead || enemy.captured) {
      enemy.deathAge += dt;
      continue;
    }
    if (!enemy.active && game.stageTime >= enemy.spawnAt) {
      enemy.active = true;
      events.push({ kind: 'spawn', id: enemy.id });
    }
    if (!enemy.active) continue;
    enemy.age += dt;
    enemy.fireIn -= dt;
    enemy.moving = enemy.fireIn > 0.9;
    if (enemy.moving) {
      const stride = enemy.pace * dt;
      let x = enemy.pos[0] + enemy.dir * stride;
      if (Math.abs(x) > enemy.limit) {
        enemy.dir = -Math.sign(x);
        x = Math.sign(x) * (2 * enemy.limit - Math.abs(x));
      }
      enemy.pos[0] = x;
      enemy.walked += stride;
    }
    if (enemy.fireIn <= 0) {
      events.push({ kind: 'enemy-fire', id: enemy.id, damage: enemy.officer ? 12 : 8 });
      enemy.fireIn = enemy.interval;
    }
  }
  if (game.enemies.every(e => e.dead || e.captured)) {
    game.phase = game.stage === STAGES.length - 1 ? 'won' : 'transition';
    game.transitionLeft = game.phase === 'transition' ? 2.2 : 0;
    events.push({ kind: game.phase });
  }
  return events;
}
