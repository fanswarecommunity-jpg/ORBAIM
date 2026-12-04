import { useEffect, useRef } from 'react';
import * as THREE from 'three';
import { RoomEnvironment } from 'three/addons/environments/RoomEnvironment.js';
import {
  computeAccuracyPercent,
  computeHitPoints,
  computeHitsPerMinute,
  STANDARD_YAW_DEG_PER_COUNT,
  type ScenarioConfig,
} from '../lib/training/scenarios';
import { soundEngine } from '../lib/audio/soundEngine';

export interface LiveArenaTelemetry {
  score: number;
  hits: number;
  misses: number;
  targetsDestroyed: number;
  accuracyPercent: number;
  avgReactionMs: number;
  hitsPerMinute: number;
  timeRemaining: number;
  elapsedSeconds: number;
  fps: number;
  frameTimeMs: number;
  pointerLocked: boolean;
  hitmarkerActive: boolean;
}

export interface ArenaCompleteSnapshot {
  scenarioId: string;
  scenarioName: string;
  difficulty: string;
  score: number;
  hits: number;
  misses: number;
  targetsDestroyed: number;
  accuracyPercent: number;
  avgReactionMs: number;
  hitsPerMinute: number;
  durationSeconds: number;
}

interface AimArena3DProps {
  scenario: ScenarioConfig;
  isPlaying: boolean;
  isPaused: boolean;
  runToken: number;
  fov: number;
  sensitivity: number;
  graphicsQuality: 'Low' | 'Medium' | 'High';
  onTelemetry: (telemetry: LiveArenaTelemetry) => void;
  onComplete: (snapshot: ArenaCompleteSnapshot) => void;
  onPointerLockChange: (locked: boolean) => void;
}

interface TargetSlot {
  active: boolean;
  group: THREE.Group;
  coreMesh: THREE.Mesh;
  coreMat: THREE.MeshStandardMaterial;
  ringMesh: THREE.Mesh;
  hitProxy: THREE.Mesh;
  velocity: THREE.Vector3;
  radius: number;
  health: number;
  maxHealth: number;
  hitFlash: number;
  spawnTimeMs: number;
  dirTimer: number;
}

interface SparkSlot {
  active: boolean;
  life: number;
  maxLife: number;
  pos: THREE.Vector3;
  vel: THREE.Vector3;
}

function detectSoftwareWebGL(): boolean {
  const probe = document.createElement('canvas');
  const gl = probe.getContext('webgl2') || probe.getContext('webgl');
  if (!gl) return true;
  const ext = gl.getExtension('WEBGL_debug_renderer_info');
  const param = ext ? ext.UNMASKED_RENDERER_WEBGL : gl.RENDERER;
  const rendererName = String(gl.getParameter(param) ?? '');
  gl.getExtension('WEBGL_lose_context')?.loseContext();
  return /SwiftShader|llvmpipe|softpipe|Software|Basic Render/i.test(rendererName);
}

function createFloorGridTexture(anisotropy: number): THREE.CanvasTexture {
  const canvas = document.createElement('canvas');
  canvas.width = 512;
  canvas.height = 512;
  const ctx = canvas.getContext('2d')!;
  ctx.fillStyle = '#0B0F18';
  ctx.fillRect(0, 0, 512, 512);

  // Subtle sub-grid
  ctx.strokeStyle = 'rgba(99, 102, 241, 0.14)';
  ctx.lineWidth = 1;
  for (let i = 0; i <= 512; i += 64) {
    ctx.beginPath();
    ctx.moveTo(i, 0);
    ctx.lineTo(i, 512);
    ctx.stroke();
    ctx.beginPath();
    ctx.moveTo(0, i);
    ctx.lineTo(512, i);
    ctx.stroke();
  }

  // Primary meter lines
  ctx.strokeStyle = 'rgba(99, 102, 241, 0.36)';
  ctx.lineWidth = 2;
  ctx.strokeRect(1, 1, 510, 510);

  const tex = new THREE.CanvasTexture(canvas);
  tex.colorSpace = THREE.SRGBColorSpace;
  tex.wrapS = THREE.RepeatWrapping;
  tex.wrapT = THREE.RepeatWrapping;
  tex.repeat.set(24, 24);
  tex.anisotropy = anisotropy;
  return tex;
}

const _rayOrigin = new THREE.Vector3();
const _rayDir = new THREE.Vector3();
const _ndc = new THREE.Vector2();
const _dummyMat = new THREE.Matrix4();
const _dummyPos = new THREE.Vector3();
const _dummyScale = new THREE.Vector3();
const _dummyQuat = new THREE.Quaternion();

export function AimArena3D({
  scenario,
  isPlaying,
  isPaused,
  runToken,
  fov,
  sensitivity,
  graphicsQuality,
  onTelemetry,
  onComplete,
  onPointerLockChange,
}: AimArena3DProps) {
  const mountRef = useRef<HTMLDivElement | null>(null);
  const scenarioRef = useRef(scenario);
  const playingRef = useRef(isPlaying);
  const pausedRef = useRef(isPaused);
  const fovRef = useRef(fov);
  const sensRef = useRef(sensitivity);
  const qualityRef = useRef(graphicsQuality);
  const onTelemetryRef = useRef(onTelemetry);
  const onCompleteRef = useRef(onComplete);
  const onLockRef = useRef(onPointerLockChange);
  const resetSignalRef = useRef(runToken);

  scenarioRef.current = scenario;
  playingRef.current = isPlaying;
  pausedRef.current = isPaused;
  fovRef.current = fov;
  sensRef.current = sensitivity;
  qualityRef.current = graphicsQuality;
  onTelemetryRef.current = onTelemetry;
  onCompleteRef.current = onComplete;
  onLockRef.current = onPointerLockChange;

  const engineResetHookRef = useRef<(() => void) | null>(null);

  useEffect(() => {
    if (resetSignalRef.current !== runToken) {
      resetSignalRef.current = runToken;
      engineResetHookRef.current?.();
    }
  }, [runToken]);

  useEffect(() => {
    const container = mountRef.current;
    if (!container) return;

    const isSoftwareGl = detectSoftwareWebGL();
    const renderer = new THREE.WebGLRenderer({
      antialias: !isSoftwareGl,
      powerPreference: 'high-performance',
    });
    renderer.outputColorSpace = THREE.SRGBColorSpace;
    renderer.toneMapping = THREE.ACESFilmicToneMapping;
    renderer.toneMappingExposure = 1.1;
    renderer.setPixelRatio(isSoftwareGl ? 1 : Math.min(window.devicePixelRatio, 2));
    renderer.shadowMap.enabled = !isSoftwareGl && qualityRef.current !== 'Low';
    renderer.shadowMap.type = THREE.PCFSoftShadowMap;
    renderer.setSize(container.clientWidth || 1280, container.clientHeight || 720);
    renderer.domElement.style.display = 'block';
    renderer.domElement.style.width = '100%';
    renderer.domElement.style.height = '100%';
    container.appendChild(renderer.domElement);

    const scene = new THREE.Scene();
    scene.background = new THREE.Color(0x080a0f);
    scene.fog = new THREE.FogExp2(0x080a0f, 0.012);

    const pmrem = new THREE.PMREMGenerator(renderer);
    const envTex = pmrem.fromScene(new RoomEnvironment(), 0.04).texture;
    scene.environment = envTex;
    pmrem.dispose();

    const camera = new THREE.PerspectiveCamera(
      fovRef.current,
      (container.clientWidth || 1280) / Math.max(1, container.clientHeight || 720),
      0.1,
      180
    );
    camera.position.set(0, 1.75, 0);
    camera.rotation.order = 'YXZ';

    // Warm/cool 3-point studio lighting rig
    const hemiLight = new THREE.HemisphereLight(0x93c5fd, 0x1e293b, 1.15);
    scene.add(hemiLight);

    const keyLight = new THREE.DirectionalLight(0xfff1e0, 2.2);
    keyLight.position.set(8, 16, 6);
    if (!isSoftwareGl) {
      keyLight.castShadow = true;
      keyLight.shadow.mapSize.set(1024, 1024);
      keyLight.shadow.camera.left = -20;
      keyLight.shadow.camera.right = 20;
      keyLight.shadow.camera.top = 20;
      keyLight.shadow.camera.bottom = -20;
      keyLight.shadow.bias = -0.0005;
    }
    scene.add(keyLight);

    const rimLight = new THREE.DirectionalLight(0x818cf8, 1.3);
    rimLight.position.set(-10, 6, -18);
    scene.add(rimLight);

    // Arena floor & tactical backdrop
    const maxAniso = isSoftwareGl ? 1 : renderer.capabilities.getMaxAnisotropy();
    const floorTex = createFloorGridTexture(maxAniso);
    const floorGeo = new THREE.PlaneGeometry(64, 64);
    const floorMat = new THREE.MeshStandardMaterial({
      color: 0xffffff,
      map: floorTex,
      roughness: 0.72,
      metalness: 0.2,
    });
    const floor = new THREE.Mesh(floorGeo, floorMat);
    floor.rotation.x = -Math.PI / 2;
    floor.receiveShadow = true;
    scene.add(floor);

    // Backrange wall & structural pillars (composite architectural framing)
    const wallGeo = new THREE.BoxGeometry(36, 12, 0.8);
    const wallMat = new THREE.MeshStandardMaterial({ color: 0x111827, roughness: 0.8, metalness: 0.2 });
    const backWall = new THREE.Mesh(wallGeo, wallMat);
    backWall.position.set(0, 6, -24);
    backWall.receiveShadow = true;
    scene.add(backWall);

    const pillarGeo = new THREE.BoxGeometry(0.9, 10, 0.9);
    const pillarMat = new THREE.MeshStandardMaterial({ color: 0x1b2438, roughness: 0.5, metalness: 0.45 });
    const stripGeo = new THREE.BoxGeometry(0.16, 7.5, 0.16);
    const stripMat = new THREE.MeshStandardMaterial({
      color: 0x818cf8,
      emissive: 0x6366f1,
      emissiveIntensity: 1.8,
      roughness: 0.25,
    });

    const pillarCoords = [
      [-11, -18],
      [11, -18],
      [-14, -10],
      [14, -10],
      [-6, -23.3],
      [6, -23.3],
    ];
    for (const [px, pz] of pillarCoords) {
      const pGroup = new THREE.Group();
      const body = new THREE.Mesh(pillarGeo, pillarMat);
      body.position.y = 5;
      const accent = new THREE.Mesh(stripGeo, stripMat);
      accent.position.set(px < 0 ? 0.46 : -0.46, 4.6, 0.46);
      pGroup.add(body, accent);
      pGroup.position.set(px, 0, pz);
      scene.add(pGroup);
    }

    // Pre-pooled Composite 3-Part Aim Orb Targets (zero runtime allocation)
    const POOL_SIZE = 12;
    const sphereGeo = new THREE.SphereGeometry(1, 24, 18);
    const ringGeo = new THREE.TorusGeometry(1.06, 0.06, 10, 28);
    const capGeo = new THREE.TorusGeometry(0.64, 0.045, 8, 20);
    const ringMat = new THREE.MeshStandardMaterial({
      color: 0x334155,
      roughness: 0.22,
      metalness: 0.85,
    });
    const capMat = new THREE.MeshStandardMaterial({
      color: 0x93c5fd,
      emissive: 0x3b82f6,
      emissiveIntensity: 1.15,
      roughness: 0.25,
      metalness: 0.4,
    });
    const proxyMat = new THREE.MeshBasicMaterial({ visible: false });

    const targets: TargetSlot[] = [];
    const hitProxies: THREE.Mesh[] = [];
    for (let i = 0; i < POOL_SIZE; i++) {
      const group = new THREE.Group();
      group.visible = false;

      const coreMat = new THREE.MeshStandardMaterial({
        color: 0x6366f1,
        emissive: 0x4f46e5,
        emissiveIntensity: 0.95,
        roughness: 0.22,
        metalness: 0.35,
      });
      const coreMesh = new THREE.Mesh(sphereGeo, coreMat);
      coreMesh.castShadow = !isSoftwareGl;

      const ringMesh = new THREE.Mesh(ringGeo, ringMat);
      ringMesh.rotation.x = Math.PI / 2;

      const polarCap = new THREE.Mesh(capGeo, capMat);
      polarCap.position.z = 0.82;

      const hitProxy = new THREE.Mesh(sphereGeo, proxyMat);
      hitProxy.userData.slotIndex = i;

      group.add(coreMesh, ringMesh, polarCap, hitProxy);
      scene.add(group);
      hitProxies.push(hitProxy);

      targets.push({
        active: false,
        group,
        coreMesh,
        coreMat,
        ringMesh,
        hitProxy,
        velocity: new THREE.Vector3(),
        radius: 0.5,
        health: 1,
        maxHealth: 1,
        hitFlash: 0,
        spawnTimeMs: 0,
        dirTimer: 0,
      });
    }

    // Pre-pooled InstancedMesh particle ring buffer for hit sparks
    const MAX_SPARKS = 96;
    const sparkGeo = new THREE.OctahedronGeometry(0.08, 0);
    const sparkMat = new THREE.MeshBasicMaterial({ color: 0xa5b4fc });
    const sparkInstanced = new THREE.InstancedMesh(sparkGeo, sparkMat, MAX_SPARKS);
    sparkInstanced.frustumCulled = false;
    sparkInstanced.instanceMatrix.setUsage(THREE.DynamicDrawUsage);
    scene.add(sparkInstanced);

    const sparks: SparkSlot[] = Array.from({ length: MAX_SPARKS }, () => ({
      active: false,
      life: 0,
      maxLife: 0.3,
      pos: new THREE.Vector3(),
      vel: new THREE.Vector3(),
    }));
    let sparkCursor = 0;

    function emitSparks(origin: THREE.Vector3, count: number) {
      for (let i = 0; i < count; i++) {
        const s = sparks[sparkCursor];
        sparkCursor = (sparkCursor + 1) % MAX_SPARKS;
        s.active = true;
        s.life = 0;
        s.maxLife = 0.22 + Math.random() * 0.16;
        s.pos.copy(origin);
        s.vel.set(
          (Math.random() - 0.5) * 9,
          (Math.random() - 0.2) * 8,
          (Math.random() - 0.5) * 9
        );
      }
    }

    // Simulation state
    let yaw = 0;
    let pitch = 0;
    let score = 0;
    let hits = 0;
    let misses = 0;
    let targetsDestroyed = 0;
    let reactionSum = 0;
    let reactionCount = 0;
    let elapsed = 0;
    let spawnCooldown = 0;
    let trackingAccum = 0;
    let mouseHeld = false;
    let hitmarkerTimer = 0;
    let runFinished = false;
    let trauma = 0;

    const raycaster = new THREE.Raycaster();

    function deactivateAll() {
      for (const t of targets) {
        t.active = false;
        t.group.visible = false;
      }
    }

    function spawnOne() {
      const slot = targets.find((t) => !t.active);
      if (!slot) return;
      const sc = scenarioRef.current;
      slot.active = true;
      slot.radius = sc.targetSize;
      slot.maxHealth = sc.id === 'TargetSwitching' ? 1.5 : 1;
      slot.health = slot.maxHealth;
      slot.hitFlash = 0;
      slot.spawnTimeMs = performance.now();
      slot.dirTimer = 0.4 + Math.random() * 0.5;
      slot.group.scale.setScalar(sc.targetSize);
      slot.group.visible = true;

      const z = -sc.targetDistance;
      if (sc.useLatticePositions) {
        const xs = [-3.2, -1.6, 0, 1.6, 3.2];
        const ys = [1.85, 3.1, 4.35];
        let placed = false;
        for (let attempt = 0; attempt < 16; attempt++) {
          const cx = xs[Math.floor(Math.random() * xs.length)];
          const cy = ys[Math.floor(Math.random() * ys.length)];
          const occupied = targets.some(
            (other) =>
              other.active &&
              Math.abs(other.group.position.x - cx) < 0.45 &&
              Math.abs(other.group.position.y - cy) < 0.45
          );
          if (!occupied) {
            slot.group.position.set(cx, cy, z);
            placed = true;
            break;
          }
        }
        if (!placed) slot.group.position.set(0, 3.1, z);
      } else {
        const spreadX = sc.targetDistance * 0.36;
        const x = (Math.random() * 2 - 1) * spreadX;
        const y = 1.65 + Math.random() * 3.1;
        slot.group.position.set(x, y, z);
      }

      if (sc.targetSpeed > 0) {
        const sign = Math.random() < 0.5 ? -1 : 1;
        slot.velocity.set(sign * sc.targetSpeed, (Math.random() - 0.5) * 1.1, 0);
      } else {
        slot.velocity.set(0, 0, 0);
      }
    }

    function resetRun() {
      deactivateAll();
      yaw = 0;
      pitch = 0;
      camera.rotation.set(0, 0, 0, 'YXZ');
      score = 0;
      hits = 0;
      misses = 0;
      targetsDestroyed = 0;
      reactionSum = 0;
      reactionCount = 0;
      elapsed = 0;
      spawnCooldown = 0;
      trackingAccum = 0;
      hitmarkerTimer = 0;
      runFinished = false;
      trauma = 0;
      const count = scenarioRef.current.targetCount;
      for (let i = 0; i < count; i++) spawnOne();
    }

    engineResetHookRef.current = resetRun;
    resetRun();

    function fireRay(clientX?: number, clientY?: number, isTrackingSample = false) {
      if (!playingRef.current || pausedRef.current || runFinished) return;

      const isLocked = document.pointerLockElement === renderer.domElement;
      if (isLocked || clientX === undefined || clientY === undefined) {
        _ndc.set(0, 0);
      } else {
        const rect = renderer.domElement.getBoundingClientRect();
        _ndc.set(
          ((clientX - rect.left) / Math.max(1, rect.width)) * 2 - 1,
          -((clientY - rect.top) / Math.max(1, rect.height)) * 2 + 1
        );
      }

      raycaster.setFromCamera(_ndc, camera);
      const activeProxies = targets.filter((t) => t.active).map((t) => t.hitProxy);
      const intersects = raycaster.intersectObjects(activeProxies, false);

      if (intersects.length > 0) {
        const hitMesh = intersects[0].object as THREE.Mesh;
        const slot = targets[hitMesh.userData.slotIndex as number];
        if (!slot || !slot.active) return;

        hits++;
        hitmarkerTimer = 0.14;
        slot.hitFlash = 1;
        trauma = Math.min(0.45, trauma + 0.12);

        if (!isTrackingSample) {
          const reaction = Math.max(45, performance.now() - slot.spawnTimeMs);
          reactionSum += reaction;
          reactionCount++;
        }

        const sc = scenarioRef.current;
        const dmg = sc.id === 'TargetSwitching' ? 0.5 : 1;
        slot.health -= dmg;

        const acc = computeAccuracyPercent(hits, misses);
        score += computeHitPoints(sc.isTrackingMode, acc);

        if (slot.health <= 0 && !sc.isTrackingMode) {
          targetsDestroyed++;
          emitSparks(slot.group.position, 10);
          soundEngine.playHit(true);
          slot.active = false;
          slot.group.visible = false;
          const activeCount = targets.filter((t) => t.active).length;
          if (activeCount < sc.targetCount) spawnOne();
        } else {
          emitSparks(intersects[0].point, 4);
          soundEngine.playHit(false);
        }
      } else {
        misses++;
        if (!isTrackingSample) {
          score = Math.max(0, score - 15);
          soundEngine.playMiss();
        }
      }
    }

    function handleMouseMove(e: MouseEvent) {
      if (!playingRef.current || pausedRef.current) return;
      if (document.pointerLockElement === renderer.domElement) {
        const radPerCount = STANDARD_YAW_DEG_PER_COUNT * sensRef.current * (Math.PI / 180);
        yaw -= e.movementX * radPerCount;
        pitch = Math.max(-1.45, Math.min(1.45, pitch - e.movementY * radPerCount));
      }
    }

    function handleMouseDown(e: MouseEvent) {
      if (e.button !== 0) return;
      if (!playingRef.current || pausedRef.current) return;
      mouseHeld = true;
      const isLocked = document.pointerLockElement === renderer.domElement;
      if (!isLocked) {
        fireRay(e.clientX, e.clientY, false);
      } else {
        fireRay(undefined, undefined, false);
      }
    }

    function handleMouseUp() {
      mouseHeld = false;
    }

    function handlePointerLockChange() {
      onLockRef.current(document.pointerLockElement === renderer.domElement);
    }

    function handleKeyDown(e: KeyboardEvent) {
      if ((e.key === 'l' || e.key === 'L') && playingRef.current && !pausedRef.current) {
        if (document.pointerLockElement === renderer.domElement) {
          document.exitPointerLock?.();
        } else {
          try {
            renderer.domElement.requestPointerLock?.();
          } catch {
            // Ignore in unsupported environments
          }
        }
      }
    }

    function handleWindowBlur() {
      mouseHeld = false;
    }

    function handleResize() {
      if (!container) return;
      const w = container.clientWidth || 1280;
      const h = Math.max(1, container.clientHeight || 720);
      camera.aspect = w / h;
      camera.updateProjectionMatrix();
      renderer.setSize(w, h);
    }

    const canvasEl = renderer.domElement;
    window.addEventListener('mousemove', handleMouseMove);
    window.addEventListener('keydown', handleKeyDown);
    canvasEl.addEventListener('mousedown', handleMouseDown);
    window.addEventListener('mouseup', handleMouseUp);
    document.addEventListener('pointerlockchange', handlePointerLockChange);
    window.addEventListener('blur', handleWindowBlur);
    const resizeObserver = new ResizeObserver(handleResize);
    resizeObserver.observe(container);

    if (!isSoftwareGl) {
      renderer.compile(scene, camera);
    }

    let frameId = 0;
    let disposed = false;
    let lastPerf = performance.now();
    let hudEmitAccum = 0.2;
    let fpsSmoothed = 60;

    function afterDraw(cb: () => void) {
      const gl = renderer.getContext() as WebGL2RenderingContext;
      if (gl && typeof gl.fenceSync === 'function') {
        const sync = gl.fenceSync(gl.SYNC_GPU_COMMANDS_COMPLETE, 0);
        gl.flush();
        const poll = () => {
          if (disposed) return;
          const state = sync && gl.getSyncParameter(sync, gl.SYNC_STATUS);
          if (state === gl.UNSIGNALED) {
            frameId = window.setTimeout(poll, 5);
          } else {
            if (sync) gl.deleteSync(sync);
            frameId = window.setTimeout(cb, 80);
          }
        };
        frameId = window.setTimeout(poll, 5);
      } else {
        frameId = window.setTimeout(cb, 80);
      }
    }

    function tick() {
      if (disposed) return;

      const now = performance.now();
      const rawDt = Math.max(0.001, (now - lastPerf) / 1000);
      lastPerf = now;
      const dt = Math.min(rawDt, 0.05);
      const instantFps = 1 / rawDt;
      fpsSmoothed = fpsSmoothed * 0.85 + instantFps * 0.15;

      if (camera.fov !== fovRef.current) {
        camera.fov = fovRef.current;
        camera.updateProjectionMatrix();
      }

      const sc = scenarioRef.current;

      if (playingRef.current && !pausedRef.current && !runFinished) {
        elapsed += dt;
        if (hitmarkerTimer > 0) hitmarkerTimer = Math.max(0, hitmarkerTimer - dt);

        if (elapsed >= sc.durationSeconds) {
          runFinished = true;
          elapsed = sc.durationSeconds;
          if (document.pointerLockElement === canvasEl) {
            document.exitPointerLock?.();
          }
          soundEngine.playComplete();
          onCompleteRef.current({
            scenarioId: sc.id,
            scenarioName: sc.name,
            difficulty: sc.difficulty,
            score,
            hits,
            misses,
            targetsDestroyed,
            accuracyPercent: computeAccuracyPercent(hits, misses),
            avgReactionMs: reactionCount > 0 ? Math.round(reactionSum / reactionCount) : 0,
            hitsPerMinute: computeHitsPerMinute(hits, elapsed),
            durationSeconds: elapsed,
          });
        } else {
          // Update targets
          const halfSpanX = sc.targetDistance * 0.42;
          const minY = 1.25;
          const maxY = 5.1;

          for (const t of targets) {
            if (!t.active) continue;
            t.ringMesh.rotation.z += dt * 1.4;
            if (t.hitFlash > 0) {
              t.hitFlash = Math.max(0, t.hitFlash - dt * 8);
              t.coreMat.emissive.setHex(t.hitFlash > 0.25 ? 0xffffff : 0x4f46e5);
              t.coreMat.emissiveIntensity = 0.95 + t.hitFlash * 1.6;
            }

            if (sc.targetSpeed > 0) {
              t.group.position.addScaledVector(t.velocity, dt);
              t.dirTimer -= dt;
              if (sc.id === 'ReactiveTracking' && t.dirTimer <= 0) {
                t.dirTimer = 0.35 + Math.random() * 0.65;
                t.velocity.x = (Math.random() < 0.5 ? -1 : 1) * sc.targetSpeed;
                t.velocity.y = (Math.random() - 0.5) * sc.targetSpeed * 0.35;
              }
              if (Math.abs(t.group.position.x) > halfSpanX) {
                t.group.position.x = Math.sign(t.group.position.x) * halfSpanX;
                t.velocity.x *= -1;
              }
              if (t.group.position.y < minY || t.group.position.y > maxY) {
                t.group.position.y = Math.max(minY, Math.min(maxY, t.group.position.y));
                t.velocity.y *= -1;
              }
            }
          }

          if (sc.isTrackingMode && mouseHeld) {
            trackingAccum += dt;
            if (trackingAccum >= 0.05) {
              trackingAccum -= 0.05;
              fireRay(undefined, undefined, true);
            }
          }

          const activeCount = targets.filter((t) => t.active).length;
          if (activeCount < sc.targetCount) {
            spawnCooldown -= dt;
            if (spawnCooldown <= 0) {
              spawnOne();
              spawnCooldown = 1 / Math.max(0.5, sc.spawnRate);
            }
          }
        }
      } else {
        // Gentle idle showcase spin when in menu/paused
        for (const t of targets) {
          if (t.active) t.ringMesh.rotation.z += dt * 0.6;
        }
      }

      // Camera shake decay
      trauma = Math.max(0, trauma - dt * 2.2);
      const shake = trauma * trauma * 0.008;
      camera.rotation.set(
        pitch + (Math.random() - 0.5) * shake,
        yaw + (Math.random() - 0.5) * shake,
        0,
        'YXZ'
      );

      // Update pooled sparks in-place
      for (let i = 0; i < MAX_SPARKS; i++) {
        const s = sparks[i];
        if (!s.active) {
          _dummyScale.set(0, 0, 0);
          _dummyMat.compose(_dummyPos.set(0, -100, 0), _dummyQuat, _dummyScale);
          sparkInstanced.setMatrixAt(i, _dummyMat);
          continue;
        }
        s.life += dt;
        if (s.life >= s.maxLife) {
          s.active = false;
          continue;
        }
        s.vel.y -= 12 * dt;
        s.pos.addScaledVector(s.vel, dt);
        const scale = Math.max(0.01, 1 - s.life / s.maxLife);
        _dummyScale.set(scale, scale, scale);
        _dummyMat.compose(s.pos, _dummyQuat, _dummyScale);
        sparkInstanced.setMatrixAt(i, _dummyMat);
      }
      sparkInstanced.instanceMatrix.needsUpdate = true;

      renderer.render(scene, camera);

      hudEmitAccum += dt;
      if (hudEmitAccum >= 0.08) {
        hudEmitAccum = 0;
        onTelemetryRef.current({
          score,
          hits,
          misses,
          targetsDestroyed,
          accuracyPercent: computeAccuracyPercent(hits, misses),
          avgReactionMs: reactionCount > 0 ? Math.round(reactionSum / reactionCount) : 0,
          hitsPerMinute: computeHitsPerMinute(hits, elapsed),
          timeRemaining: Math.max(0, sc.durationSeconds - elapsed),
          elapsedSeconds: elapsed,
          fps: Math.max(1, Math.round(fpsSmoothed)),
          frameTimeMs: Math.round(rawDt * 1000 * 10) / 10,
          pointerLocked: document.pointerLockElement === canvasEl,
          hitmarkerActive: hitmarkerTimer > 0,
        });
      }

      if (isSoftwareGl) afterDraw(tick);
      else frameId = requestAnimationFrame(tick);
    }

    tick();

    return () => {
      disposed = true;
      cancelAnimationFrame(frameId);
      clearTimeout(frameId);
      resizeObserver.disconnect();
      window.removeEventListener('mousemove', handleMouseMove);
      window.removeEventListener('keydown', handleKeyDown);
      canvasEl.removeEventListener('mousedown', handleMouseDown);
      window.removeEventListener('mouseup', handleMouseUp);
      document.removeEventListener('pointerlockchange', handlePointerLockChange);
      window.removeEventListener('blur', handleWindowBlur);
      if (document.pointerLockElement === canvasEl) {
        document.exitPointerLock?.();
      }
      floorTex.dispose();
      floorGeo.dispose();
      floorMat.dispose();
      wallGeo.dispose();
      wallMat.dispose();
      pillarGeo.dispose();
      pillarMat.dispose();
      stripGeo.dispose();
      stripMat.dispose();
      sphereGeo.dispose();
      ringGeo.dispose();
      capGeo.dispose();
      ringMat.dispose();
      capMat.dispose();
      proxyMat.dispose();
      sparkGeo.dispose();
      sparkMat.dispose();
      envTex.dispose();
      for (const t of targets) t.coreMat.dispose();
      renderer.dispose();
      if (container.contains(canvasEl)) container.removeChild(canvasEl);
    };
  }, []);

  return <div ref={mountRef} data-testid="aim-arena-canvas" className="w-full h-full select-none" />;
}
