import React, {
  Component,
  ErrorInfo,
  MutableRefObject,
  ReactNode,
  useCallback,
  useEffect,
  useMemo,
  useRef,
  useState,
} from 'react';
import { Canvas, ThreeEvent, useFrame, useThree } from '@react-three/fiber';
import { ContactShadows, Environment, Lightformer, OrbitControls } from '@react-three/drei';
import * as THREE from 'three';
import { GLTFLoader } from 'three/examples/jsm/loaders/GLTFLoader.js';
import type { OrbitControls as OrbitControlsImpl } from 'three-stdlib';
import { CONTROL_DISPLAY_NAMES, CONTROL_IDS } from '../data/defaults';
import { ControlId, TelemetryFrame } from '../types/studio';
import {
  extractControllerPartsFromScene,
  ExtractedControllerModel,
  ExtractedSubMesh,
  registerPbrSpecularGlossinessPlugin,
  ShoulderId,
} from '../utils/controllerGlb';

interface Controller3DProps {
  selectedControl: ControlId;
  onSelectControl: (id: ControlId) => void;
  telemetryRef: MutableRefObject<TelemetryFrame>;
  telemetryActivity?: number;
  reducedMotion: boolean;
  resetViewSignal: number;
}

const GLB_MODEL_URL = './models/xbox_controller.glb';
const DEFAULT_CAM_POS = new THREE.Vector3(0, 0.55, 6.05);
const DEFAULT_TARGET = new THREE.Vector3(0, -0.06, 0);
const BASE_ROOT_Y = -0.1;
const Z_AXIS = new THREE.Vector3(0, 0, 1);
const COLOR_BLACK = new THREE.Color('#000000');
const COLOR_GREEN_BASE = new THREE.Color('#22C55E');
const COLOR_GREEN_ACTIVE = new THREE.Color('#4ADE80');
const COLOR_GUIDE_EMISSIVE = new THREE.Color('#E2E8F0');
const IDLE_SETTLE_MS = 1500;

function detectWebGL2(): boolean {
  if (typeof window === 'undefined' || typeof document === 'undefined') return false;
  try {
    const canvas = document.createElement('canvas');
    const gl = canvas.getContext('webgl2') || canvas.getContext('webgl');
    return Boolean(gl);
  } catch {
    return false;
  }
}

interface ControllerSceneProps {
  selectedControl: ControlId;
  onSelectControl: (id: ControlId) => void;
  telemetryRef: MutableRefObject<TelemetryFrame>;
  telemetryActivity: number;
  reducedMotion: boolean;
  resetViewSignal: number;
  isHidden: boolean;
  onLoadFailed: () => void;
}

type InteractivePartKey =
  | 'A'
  | 'B'
  | 'X'
  | 'Y'
  | 'LB'
  | 'RB'
  | 'LT'
  | 'RT'
  | 'BACK'
  | 'START'
  | 'LS'
  | 'RS'
  | 'DPAD';

const ControllerMeshGroup: React.FC<ControllerSceneProps> = ({
  selectedControl,
  onSelectControl,
  telemetryRef,
  telemetryActivity,
  reducedMotion,
  resetViewSignal,
  isHidden,
  onLoadFailed,
}) => {
  const invalidate = useThree((s) => s.invalidate);
  const rootRef = useRef<THREE.Group>(null);
  const controlsRef = useRef<OrbitControlsImpl | null>(null);
  const resettingRef = useRef(false);
  const activeUntilRef = useRef<number>(0);
  const activeSetRef = useRef<Set<ControlId>>(new Set());
  const [hovered, setHovered] = useState<ControlId | null>(null);
  const [model, setModel] = useState<ExtractedControllerModel | null>(null);

  // Animated part refs
  const lsRef = useRef<THREE.Group>(null);
  const rsRef = useRef<THREE.Group>(null);
  const ltRef = useRef<THREE.Group>(null);
  const rtRef = useRef<THREE.Group>(null);
  const lbRef = useRef<THREE.Group>(null);
  const rbRef = useRef<THREE.Group>(null);
  const dpadRef = useRef<THREE.Group>(null);
  const aRef = useRef<THREE.Group>(null);
  const bRef = useRef<THREE.Group>(null);
  const xRef = useRef<THREE.Group>(null);
  const yRef = useRef<THREE.Group>(null);
  const backRef = useRef<THREE.Group>(null);
  const startRef = useRef<THREE.Group>(null);

  // Per-control highlight rings & shoulder overlays
  const ringMatRefs = useRef<Partial<Record<ControlId, THREE.MeshStandardMaterial>>>({});
  const shoulderMatRefs = useRef<Partial<Record<ShoulderId, THREE.MeshStandardMaterial>>>({});

  // Smooth scalar animation state for button depressions
  const depressRef = useRef<Record<'A' | 'B' | 'X' | 'Y' | 'BACK' | 'START', number>>({
    A: 0,
    B: 0,
    X: 0,
    Y: 0,
    BACK: 0,
    START: 0,
  });

  const wakeRender = useCallback(
    (durationMs = IDLE_SETTLE_MS) => {
      if (isHidden) return;
      const target = performance.now() + durationMs;
      if (target > activeUntilRef.current) {
        activeUntilRef.current = target;
      }
      invalidate();
    },
    [invalidate, isHidden]
  );

  // Load local xbox_controller.glb with KHR_materials_pbrSpecularGlossiness plugin
  useEffect(() => {
    let cancelled = false;
    let loadedModel: ExtractedControllerModel | null = null;

    const loader = new GLTFLoader();
    registerPbrSpecularGlossinessPlugin(loader);

    loader.load(
      GLB_MODEL_URL,
      (gltf) => {
        if (cancelled) {
          gltf.scene.traverse((obj) => {
            const m = obj as THREE.Mesh;
            if (m.isMesh) {
              m.geometry?.dispose();
              const mats = Array.isArray(m.material) ? m.material : [m.material];
              mats.forEach((mat) => {
                if (!mat) return;
                const std = mat as THREE.MeshStandardMaterial;
                std.map?.dispose();
                std.roughnessMap?.dispose();
                std.normalMap?.dispose();
                mat.dispose();
              });
            }
          });
          return;
        }
        try {
          loadedModel = extractControllerPartsFromScene(gltf.scene);
          // Dispose original loader scene wrapper geometries/materials (textures are retained by extracted model)
          gltf.scene.traverse((obj) => {
            const m = obj as THREE.Mesh;
            if (m.isMesh) {
              m.geometry?.dispose();
              const mats = Array.isArray(m.material) ? m.material : [m.material];
              mats.forEach((mat) => mat?.dispose());
            }
          });
          setModel(loadedModel);
          wakeRender(IDLE_SETTLE_MS);
        } catch {
          onLoadFailed();
        }
      },
      undefined,
      () => {
        if (!cancelled) {
          onLoadFailed();
        }
      }
    );

    return () => {
      cancelled = true;
      loadedModel?.dispose();
    };
  }, [onLoadFailed, wakeRender]);

  // Lightweight shared UI ring & hit geometries (disposed on unmount)
  const uiAssets = useMemo(() => {
    const ringFaceGeo = new THREE.TorusGeometry(0.142, 0.011, 8, 28);
    const ringStickGeo = new THREE.TorusGeometry(0.172, 0.011, 8, 28);
    const ringSystemGeo = new THREE.TorusGeometry(0.095, 0.009, 8, 22);
    const ringDpadGeo = new THREE.TorusGeometry(0.072, 0.009, 8, 20);
    const dpadHitGeo = new THREE.BoxGeometry(0.18, 0.18, 0.14);
    const invisibleHitMat = new THREE.MeshBasicMaterial();

    return {
      geos: {
        ringFaceGeo,
        ringStickGeo,
        ringSystemGeo,
        ringDpadGeo,
        dpadHitGeo,
      },
      invisibleHitMat,
    };
  }, []);

  useEffect(() => {
    return () => {
      Object.values(uiAssets.geos).forEach((g) => g.dispose());
      uiAssets.invisibleHitMat.dispose();
    };
  }, [uiAssets]);

  // Clone lightweight per-part materials sharing the single GLB diffuse/roughness textures
  const partMaterials = useMemo(() => {
    if (!model) return null;
    const base = model.baseMaterial;
    const makeClone = () => base.clone();

    const shellMat = makeClone();
    const guideMat = makeClone();
    if (guideMat.map) {
      guideMat.emissive.copy(COLOR_GUIDE_EMISSIVE);
      guideMat.emissiveMap = guideMat.map;
      guideMat.emissiveIntensity = 0.22;
    }

    const byPart: Record<InteractivePartKey, THREE.MeshStandardMaterial> = {
      A: makeClone(),
      B: makeClone(),
      X: makeClone(),
      Y: makeClone(),
      LB: makeClone(),
      RB: makeClone(),
      LT: makeClone(),
      RT: makeClone(),
      BACK: makeClone(),
      START: makeClone(),
      LS: makeClone(),
      RS: makeClone(),
      DPAD: makeClone(),
    };

    const makeShoulderMat = () =>
      new THREE.MeshStandardMaterial({
        color: '#22C55E',
        emissive: '#22C55E',
        emissiveIntensity: 0,
        roughness: 0.3,
        metalness: 0.1,
        transparent: true,
        opacity: 0,
        depthWrite: false,
        polygonOffset: true,
        polygonOffsetFactor: -2,
        polygonOffsetUnits: -2,
      });

    const shoulderMats: Record<ShoulderId, THREE.MeshStandardMaterial> = {
      LB: makeShoulderMat(),
      RB: makeShoulderMat(),
      LT: makeShoulderMat(),
      RT: makeShoulderMat(),
    };

    return { shellMat, guideMat, byPart, shoulderMats };
  }, [model]);

  useEffect(() => {
    return () => {
      if (!partMaterials) return;
      partMaterials.shellMat.dispose();
      partMaterials.guideMat.dispose();
      Object.values(partMaterials.byPart).forEach((m) => m.dispose());
      Object.values(partMaterials.shoulderMats).forEach((m) => m.dispose());
    };
  }, [partMaterials]);

  useEffect(() => {
    document.body.style.cursor = hovered ? 'pointer' : 'auto';
    return () => {
      document.body.style.cursor = 'auto';
    };
  }, [hovered]);

  useEffect(() => {
    if (!isHidden) {
      wakeRender(IDLE_SETTLE_MS);
    }
  }, [selectedControl, hovered, telemetryActivity, reducedMotion, isHidden, wakeRender]);

  useEffect(() => {
    if (resetViewSignal > 0) {
      resettingRef.current = true;
      wakeRender(IDLE_SETTLE_MS);
    }
  }, [resetViewSignal, wakeRender]);

  const handleControlClick = useCallback(
    (id: ControlId) => (e: ThreeEvent<MouseEvent>) => {
      e.stopPropagation();
      onSelectControl(id);
      wakeRender(IDLE_SETTLE_MS);
    },
    [onSelectControl, wakeRender]
  );

  const handleControlPointerDown = useCallback(
    (id: ControlId) => (e: ThreeEvent<PointerEvent>) => {
      if (e.button !== 0) return;
      e.stopPropagation();
      onSelectControl(id);
      wakeRender(IDLE_SETTLE_MS);
    },
    [onSelectControl, wakeRender]
  );

  const handleDpadSurfaceClick = useCallback(
    (e: ThreeEvent<MouseEvent>) => {
      e.stopPropagation();
      if (!dpadRef.current) return;
      const localPt = dpadRef.current.worldToLocal(e.point.clone());
      const id: ControlId =
        Math.abs(localPt.x) > Math.abs(localPt.y)
          ? localPt.x >= 0
            ? 'DPAD_RIGHT'
            : 'DPAD_LEFT'
          : localPt.y >= 0
            ? 'DPAD_UP'
            : 'DPAD_DOWN';
      onSelectControl(id);
      wakeRender(IDLE_SETTLE_MS);
    },
    [onSelectControl, wakeRender]
  );

  const handlePointerOver = useCallback(
    (id: ControlId) => (e: ThreeEvent<PointerEvent>) => {
      e.stopPropagation();
      setHovered(id);
      wakeRender(IDLE_SETTLE_MS);
    },
    [wakeRender]
  );

  const handlePointerOut = useCallback(
    (e: ThreeEvent<PointerEvent>) => {
      e.stopPropagation();
      setHovered(null);
      wakeRender(IDLE_SETTLE_MS);
    },
    [wakeRender]
  );

  useFrame((state, delta) => {
    if (isHidden) return;

    const dt = Math.min(delta, 0.05);
    const frame = telemetryRef.current;
    const activeSet = activeSetRef.current;
    activeSet.clear();
    for (let i = 0; i < frame.activeControls.length; i += 1) {
      activeSet.add(frame.activeControls[i]);
    }

    const hasActiveControls = activeSet.size > 0;
    const hasStickDeflection =
      Math.abs(frame.sticks.lxNorm) > 0.01 ||
      Math.abs(frame.sticks.lyNorm) > 0.01 ||
      Math.abs(frame.sticks.rxNorm) > 0.01 ||
      Math.abs(frame.sticks.ryNorm) > 0.01;
    const hasTriggerPull = frame.triggers.lt > 2 || frame.triggers.rt > 2;

    if (resettingRef.current && controlsRef.current) {
      state.camera.position.lerp(DEFAULT_CAM_POS, 0.14);
      controlsRef.current.target.lerp(DEFAULT_TARGET, 0.14);
      controlsRef.current.update();
      if (state.camera.position.distanceTo(DEFAULT_CAM_POS) < 0.015) {
        state.camera.position.copy(DEFAULT_CAM_POS);
        controlsRef.current.target.copy(DEFAULT_TARGET);
        controlsRef.current.update();
        resettingRef.current = false;
      }
    }

    const now = performance.now();
    const isWithinActiveWindow = now < activeUntilRef.current;
    if (rootRef.current) {
      const targetFloat =
        reducedMotion || !isWithinActiveWindow
          ? BASE_ROOT_Y
          : BASE_ROOT_Y + Math.sin(state.clock.elapsedTime * 1.1) * 0.012;
      rootRef.current.position.y = THREE.MathUtils.lerp(
        rootRef.current.position.y,
        targetFloat,
        0.12
      );
    }

    if (model) {
      const { parts, shoulders } = model;

      // Left & Right Thumbsticks: pivot smoothly around socket base and depress on click
      if (lsRef.current && parts.LS) {
        const targetRx = -frame.sticks.lyNorm * 0.3;
        const targetRy = frame.sticks.lxNorm * 0.3;
        const targetZ = parts.LS.pivot.z - (activeSet.has('LS') ? 0.045 : 0);
        lsRef.current.rotation.x = THREE.MathUtils.lerp(lsRef.current.rotation.x, targetRx, 0.35);
        lsRef.current.rotation.y = THREE.MathUtils.lerp(lsRef.current.rotation.y, targetRy, 0.35);
        lsRef.current.position.z = THREE.MathUtils.lerp(lsRef.current.position.z, targetZ, 0.4);
      }
      if (rsRef.current && parts.RS) {
        const targetRx = -frame.sticks.ryNorm * 0.3;
        const targetRy = frame.sticks.rxNorm * 0.3;
        const targetZ = parts.RS.pivot.z - (activeSet.has('RS') ? 0.045 : 0);
        rsRef.current.rotation.x = THREE.MathUtils.lerp(rsRef.current.rotation.x, targetRx, 0.35);
        rsRef.current.rotation.y = THREE.MathUtils.lerp(rsRef.current.rotation.y, targetRy, 0.35);
        rsRef.current.position.z = THREE.MathUtils.lerp(rsRef.current.position.z, targetZ, 0.4);
      }

      // Triggers (LT / RT): analog pivot + inward travel + proportional green glow
      if (ltRef.current && shoulders.LT) {
        const ltNorm = frame.triggers.lt / 255;
        ltRef.current.rotation.x = THREE.MathUtils.lerp(
          ltRef.current.rotation.x,
          -ltNorm * 0.26,
          0.4
        );
        ltRef.current.position.z = THREE.MathUtils.lerp(
          ltRef.current.position.z,
          shoulders.LT.pivot.z - ltNorm * 0.032,
          0.4
        );
      }
      if (rtRef.current && shoulders.RT) {
        const rtNorm = frame.triggers.rt / 255;
        rtRef.current.rotation.x = THREE.MathUtils.lerp(
          rtRef.current.rotation.x,
          -rtNorm * 0.26,
          0.4
        );
        rtRef.current.position.z = THREE.MathUtils.lerp(
          rtRef.current.position.z,
          shoulders.RT.pivot.z - rtNorm * 0.032,
          0.4
        );
      }

      // Bumpers (LB / RB): physical depression downward
      if (lbRef.current && shoulders.LB) {
        const targetY = shoulders.LB.pivot.y - (activeSet.has('LB') ? 0.045 : 0);
        lbRef.current.position.y = THREE.MathUtils.lerp(lbRef.current.position.y, targetY, 0.45);
      }
      if (rbRef.current && shoulders.RB) {
        const targetY = shoulders.RB.pivot.y - (activeSet.has('RB') ? 0.045 : 0);
        rbRef.current.position.y = THREE.MathUtils.lerp(rbRef.current.position.y, targetY, 0.45);
      }

      // Face buttons (A / B / X / Y / BACK / START): depress inward along face normal
      const lerpRate = Math.min(1, dt * 28);
      const animateButtonNormal = (
        ref: React.RefObject<THREE.Group>,
        part: ExtractedSubMesh | null,
        id: 'A' | 'B' | 'X' | 'Y' | 'BACK' | 'START',
        travel: number
      ) => {
        if (!ref.current || !part) return;
        const target = activeSet.has(id) ? travel : 0;
        depressRef.current[id] = THREE.MathUtils.lerp(depressRef.current[id], target, lerpRate);
        ref.current.position
          .copy(part.pivot)
          .addScaledVector(part.normal, -depressRef.current[id]);
      };

      animateButtonNormal(aRef, parts.A, 'A', 0.048);
      animateButtonNormal(bRef, parts.B, 'B', 0.048);
      animateButtonNormal(xRef, parts.X, 'X', 0.048);
      animateButtonNormal(yRef, parts.Y, 'Y', 0.048);
      animateButtonNormal(backRef, parts.BACK, 'BACK', 0.032);
      animateButtonNormal(startRef, parts.START, 'START', 0.032);

      // D-Pad: tilt cleanly toward active cardinal direction
      if (dpadRef.current) {
        const tiltX =
          (activeSet.has('DPAD_DOWN') ? 0.14 : 0) - (activeSet.has('DPAD_UP') ? 0.14 : 0);
        const tiltY =
          (activeSet.has('DPAD_RIGHT') ? 0.14 : 0) - (activeSet.has('DPAD_LEFT') ? 0.14 : 0);
        dpadRef.current.rotation.x = THREE.MathUtils.lerp(dpadRef.current.rotation.x, tiltX, 0.45);
        dpadRef.current.rotation.y = THREE.MathUtils.lerp(dpadRef.current.rotation.y, tiltY, 0.45);
      }

      // Subtle green emissive tint on active/selected/hovered GLB sub-meshes
      if (partMaterials) {
        const updatePartMat = (key: InteractivePartKey, ids: ControlId[], analogRatio = 0) => {
          const mat = partMaterials.byPart[key];
          const isActive = ids.some((id) => activeSet.has(id)) || analogRatio > 0.12;
          const isSelected = ids.includes(selectedControl);
          const isHover = hovered !== null && ids.includes(hovered);
          const targetEmissive = Math.max(
            isActive ? 0.52 : isSelected ? 0.24 : isHover ? 0.14 : 0,
            analogRatio * 0.55
          );
          mat.emissiveIntensity = THREE.MathUtils.lerp(
            mat.emissiveIntensity,
            targetEmissive,
            0.3
          );
          if (targetEmissive > 0.005 || mat.emissiveIntensity > 0.005) {
            mat.emissive.copy(isActive ? COLOR_GREEN_ACTIVE : COLOR_GREEN_BASE);
          } else {
            mat.emissive.copy(COLOR_BLACK);
          }
        };

        updatePartMat('A', ['A']);
        updatePartMat('B', ['B']);
        updatePartMat('X', ['X']);
        updatePartMat('Y', ['Y']);
        updatePartMat('BACK', ['BACK']);
        updatePartMat('START', ['START']);
        updatePartMat('LS', ['LS']);
        updatePartMat('RS', ['RS']);
        updatePartMat('DPAD', ['DPAD_UP', 'DPAD_DOWN', 'DPAD_LEFT', 'DPAD_RIGHT']);
      }

      // Contoured shoulder highlight overlays for LB, RB, LT, RT
      (['LB', 'RB', 'LT', 'RT'] as ShoulderId[]).forEach((id) => {
        const mat = shoulderMatRefs.current[id];
        if (!mat) return;
        const isSelected = selectedControl === id;
        const isActive = activeSet.has(id);
        const isHover = hovered === id;
        const analogRatio =
          id === 'LT' ? frame.triggers.lt / 255 : id === 'RT' ? frame.triggers.rt / 255 : 0;
        const targetOpacity = Math.max(
          isActive ? 0.56 : isSelected ? 0.36 : isHover ? 0.24 : 0,
          analogRatio * 0.62
        );
        const targetEmissive = Math.max(
          isActive ? 2.1 : isSelected ? 1.4 : isHover ? 0.85 : 0,
          analogRatio * 2.2
        );
        mat.opacity = THREE.MathUtils.lerp(mat.opacity, targetOpacity, 0.32);
        mat.emissiveIntensity = THREE.MathUtils.lerp(mat.emissiveIntensity, targetEmissive, 0.32);
        const targetCol = isActive || analogRatio > 0.15 ? COLOR_GREEN_ACTIVE : COLOR_GREEN_BASE;
        mat.color.copy(targetCol);
        mat.emissive.copy(targetCol);
      });
    }

    // Selection & active torus rings
    for (let i = 0; i < CONTROL_IDS.length; i += 1) {
      const id = CONTROL_IDS[i];
      const mat = ringMatRefs.current[id];
      if (!mat) continue;
      const isSelected = selectedControl === id;
      const isActive = activeSet.has(id);
      const isHover = hovered === id;
      const targetOpacity = isSelected ? 0.96 : isActive ? 0.88 : isHover ? 0.58 : 0.0;
      const targetEmissive = isActive ? 2.4 : isSelected ? 1.85 : isHover ? 0.9 : 0;
      mat.opacity = THREE.MathUtils.lerp(mat.opacity, targetOpacity, 0.3);
      mat.emissiveIntensity = THREE.MathUtils.lerp(mat.emissiveIntensity, targetEmissive, 0.3);
      const targetCol = isActive ? COLOR_GREEN_ACTIVE : COLOR_GREEN_BASE;
      mat.color.copy(targetCol);
      mat.emissive.copy(targetCol);
    }

    if (
      isWithinActiveWindow ||
      resettingRef.current ||
      hasActiveControls ||
      hasStickDeflection ||
      hasTriggerPull
    ) {
      invalidate();
    }
  });

  const renderRing = (
    id: ControlId,
    ringGeo: THREE.TorusGeometry,
    pos: [number, number, number],
    quat?: THREE.Quaternion
  ) => (
    <mesh position={pos} quaternion={quat} geometry={ringGeo} raycast={() => null}>
      <meshStandardMaterial
        ref={(mat) => {
          if (mat) ringMatRefs.current[id] = mat;
        }}
        color="#22C55E"
        emissive="#22C55E"
        emissiveIntensity={selectedControl === id ? 1.85 : 0}
        transparent
        opacity={selectedControl === id ? 0.96 : 0}
        roughness={0.25}
      />
    </mesh>
  );

  const renderFaceButton = (
    id: 'A' | 'B' | 'X' | 'Y' | 'BACK' | 'START',
    part: ExtractedSubMesh | null,
    ref: React.RefObject<THREE.Group>,
    ringGeo: THREE.TorusGeometry
  ) => {
    if (!part || !partMaterials) return null;
    const ringQuat = new THREE.Quaternion().setFromUnitVectors(Z_AXIS, part.normal);
    const ringOffset = Math.max(part.maxLocalZ + 0.012, 0.055);
    const ringPos: [number, number, number] = [
      part.normal.x * ringOffset,
      part.normal.y * ringOffset,
      part.normal.z * ringOffset,
    ];
    return (
      <group
        key={id}
        ref={ref}
        position={[part.pivot.x, part.pivot.y, part.pivot.z]}
        onClick={handleControlClick(id)}
        onPointerDown={handleControlPointerDown(id)}
        onPointerOver={handlePointerOver(id)}
        onPointerOut={handlePointerOut}
      >
        <mesh
          geometry={part.geometry}
          material={partMaterials.byPart[id]}
          castShadow
          receiveShadow
        />
        {renderRing(id, ringGeo, ringPos, ringQuat)}
      </group>
    );
  };

  const renderStick = (
    id: 'LS' | 'RS',
    part: ExtractedSubMesh | null,
    ref: React.RefObject<THREE.Group>
  ) => {
    if (!part || !partMaterials) return null;
    return (
      <group
        ref={ref}
        position={[part.pivot.x, part.pivot.y, part.pivot.z]}
        onClick={handleControlClick(id)}
        onPointerDown={handleControlPointerDown(id)}
        onPointerOver={handlePointerOver(id)}
        onPointerOut={handlePointerOut}
      >
        <mesh
          geometry={part.geometry}
          material={partMaterials.byPart[id]}
          castShadow
          receiveShadow
        />
        {renderRing(id, uiAssets.geos.ringStickGeo, [0, 0, part.maxLocalZ + 0.01])}
      </group>
    );
  };

  const renderShoulder = (
    id: ShoulderId,
    ref: React.RefObject<THREE.Group>
  ) => {
    const patch = model?.shoulders[id];
    if (!patch || !partMaterials) return null;
    return (
      <group
        key={id}
        ref={ref}
        position={[patch.pivot.x, patch.pivot.y, patch.pivot.z]}
        onClick={handleControlClick(id)}
        onPointerDown={handleControlPointerDown(id)}
        onPointerOver={handlePointerOver(id)}
        onPointerOut={handlePointerOut}
      >
        <mesh
          geometry={patch.geometry}
          material={partMaterials.byPart[id]}
          castShadow
          receiveShadow
        />
      </group>
    );
  };

  const dpadCardinals: Array<{ id: ControlId; pos: [number, number] }> = [
    { id: 'DPAD_UP', pos: [0, 0.175] },
    { id: 'DPAD_DOWN', pos: [0, -0.175] },
    { id: 'DPAD_LEFT', pos: [-0.175, 0] },
    { id: 'DPAD_RIGHT', pos: [0.175, 0] },
  ];

  return (
    <>
      <Environment resolution={64}>
        <Lightformer
          form="rect"
          intensity={2.4}
          color="#ffffff"
          position={[0, 5.5, 2.5]}
          rotation={[Math.PI / 2, 0, 0]}
          scale={[8, 3.5, 1]}
        />
        <Lightformer
          form="rect"
          intensity={1.5}
          color="#d1fae5"
          position={[-4.8, 1.8, 2.2]}
          rotation={[0, Math.PI / 2, 0]}
          scale={[3.5, 4.5, 1]}
        />
        <Lightformer
          form="rect"
          intensity={1.7}
          color="#e2e8f0"
          position={[4.8, 1.8, 2.2]}
          rotation={[0, -Math.PI / 2, 0]}
          scale={[3.5, 4.5, 1]}
        />
        <Lightformer
          form="rect"
          intensity={1.4}
          color="#cbd5e1"
          position={[0, 2.6, -4]}
          rotation={[0, 0, 0]}
          scale={[6, 2, 1]}
        />
      </Environment>

      <ambientLight intensity={0.48} />
      <directionalLight
        position={[2.4, 4.5, 4.2]}
        intensity={2.5}
        castShadow
        shadow-mapSize-width={512}
        shadow-mapSize-height={512}
        shadow-camera-near={0.5}
        shadow-camera-far={16}
      />
      <directionalLight position={[-1.8, 3.2, -2.5]} intensity={1.15} color="#cbd5e1" />
      <pointLight position={[-2.4, -0.3, 0.4]} intensity={1.2} color="#22C55E" distance={7} />
      <pointLight position={[2.4, -0.3, 0.4]} intensity={1.0} color="#22C55E" distance={7} />

      <OrbitControls
        ref={controlsRef}
        enablePan={false}
        minDistance={3.8}
        maxDistance={9.2}
        minPolarAngle={0.42}
        maxPolarAngle={Math.PI * 0.72}
        enableDamping
        dampingFactor={0.08}
        target={[0, -0.06, 0]}
        onStart={() => {
          resettingRef.current = false;
          wakeRender(IDLE_SETTLE_MS);
        }}
        onChange={() => {
          wakeRender(IDLE_SETTLE_MS);
        }}
      />

      {model && partMaterials && (
        <group ref={rootRef} position={[0, BASE_ROOT_Y, 0]} rotation={[-0.22, 0, 0]}>
          {/* Main Xbox Controller Body Shell & Grips (from xbox_controller.glb) */}
          {model.parts.SHELL && (
            <mesh
              geometry={model.parts.SHELL.geometry}
              material={partMaterials.shellMat}
              castShadow
              receiveShadow
            />
          )}

          {/* Illuminated Xbox Guide Button */}
          {model.parts.GUIDE && (
            <mesh
              position={[
                model.parts.GUIDE.pivot.x,
                model.parts.GUIDE.pivot.y,
                model.parts.GUIDE.pivot.z,
              ]}
              geometry={model.parts.GUIDE.geometry}
              material={partMaterials.guideMat}
              castShadow
            />
          )}

          {/* Contoured Clickable & Animated Shoulder Overlays (LB / RB / LT / RT) */}
          {renderShoulder('LB', lbRef)}
          {renderShoulder('RB', rbRef)}
          {renderShoulder('LT', ltRef)}
          {renderShoulder('RT', rtRef)}

          {/* View (BACK) & Menu (START) Buttons */}
          {renderFaceButton('BACK', model.parts.BACK, backRef, uiAssets.geos.ringSystemGeo)}
          {renderFaceButton('START', model.parts.START, startRef, uiAssets.geos.ringSystemGeo)}

          {/* Left & Right Thumbsticks (LS / RS) */}
          {renderStick('LS', model.parts.LS, lsRef)}
          {renderStick('RS', model.parts.RS, rsRef)}

          {/* D-Pad with 4 Clickable Cardinal Hit Regions */}
          {model.parts.DPAD && (
            <group
              ref={dpadRef}
              position={[
                model.parts.DPAD.pivot.x,
                model.parts.DPAD.pivot.y,
                model.parts.DPAD.pivot.z,
              ]}
            >
              <mesh
                geometry={model.parts.DPAD.geometry}
                material={partMaterials.byPart.DPAD}
                castShadow
                receiveShadow
                onClick={handleDpadSurfaceClick}
              />
              {dpadCardinals.map(({ id, pos }) => {
                const hitZ = Math.max((model.parts.DPAD?.maxLocalZ ?? 0.1) - 0.01, 0.06);
                const ringZ = Math.max((model.parts.DPAD?.maxLocalZ ?? 0.1) + 0.012, 0.09);
                return (
                  <group
                    key={id}
                    position={[pos[0], pos[1], 0]}
                    onClick={handleControlClick(id)}
                    onPointerOver={handlePointerOver(id)}
                    onPointerOut={handlePointerOut}
                  >
                    <mesh
                      position={[0, 0, hitZ]}
                      visible={false}
                      geometry={uiAssets.geos.dpadHitGeo}
                      material={uiAssets.invisibleHitMat}
                    />
                    {renderRing(id, uiAssets.geos.ringDpadGeo, [0, 0, ringZ])}
                  </group>
                );
              })}
            </group>
          )}

          {/* Face Buttons (A / B / X / Y) */}
          {renderFaceButton('A', model.parts.A, aRef, uiAssets.geos.ringFaceGeo)}
          {renderFaceButton('B', model.parts.B, bRef, uiAssets.geos.ringFaceGeo)}
          {renderFaceButton('X', model.parts.X, xRef, uiAssets.geos.ringFaceGeo)}
          {renderFaceButton('Y', model.parts.Y, yRef, uiAssets.geos.ringFaceGeo)}
        </group>
      )}

      <ContactShadows
        position={[0, -1.52, 0]}
        opacity={0.62}
        scale={7.2}
        blur={2.4}
        far={3.4}
        frames={1}
        resolution={256}
      />
    </>
  );
};

interface FallbackProps {
  selectedControl: ControlId;
  onSelectControl: (id: ControlId) => void;
  telemetryRef: MutableRefObject<TelemetryFrame>;
  onRetryWebGL?: () => void;
  reason?: string;
}

export const ControllerFallbackCard: React.FC<FallbackProps> = ({
  selectedControl,
  onSelectControl,
  telemetryRef,
  onRetryWebGL,
  reason,
}) => {
  const [activeSet, setActiveSet] = useState<Set<ControlId>>(new Set());

  useEffect(() => {
    const id = window.setInterval(() => {
      setActiveSet(new Set(telemetryRef.current.activeControls));
    }, 100);
    return () => window.clearInterval(id);
  }, [telemetryRef]);

  return (
    <div
      className="webgl-fallback-card"
      role="region"
      aria-label="Interactive Controller Selector Fallback"
    >
      <div className="webgl-fallback-header">
        <div>
          <div className="webgl-fallback-title">Interactive Controller Layout</div>
          <div className="webgl-fallback-subtitle">
            {reason ?? '3D WebGL context unavailable — select any control below to configure.'}
          </div>
        </div>
        {onRetryWebGL && (
          <button type="button" className="btn-secondary" onClick={onRetryWebGL}>
            Retry 3D View
          </button>
        )}
      </div>

      <div className="webgl-fallback-grid">
        {CONTROL_IDS.map((id) => {
          const isSelected = selectedControl === id;
          const isActive = activeSet.has(id);
          return (
            <button
              key={id}
              type="button"
              className={`fallback-ctrl-btn ${isSelected ? 'selected' : ''} ${
                isActive ? 'active' : ''
              }`}
              onClick={() => onSelectControl(id)}
              aria-pressed={isSelected}
              title={CONTROL_DISPLAY_NAMES[id]}
            >
              <span className="fallback-ctrl-id">{id}</span>
              <span className="fallback-ctrl-name">{CONTROL_DISPLAY_NAMES[id]}</span>
            </button>
          );
        })}
      </div>
    </div>
  );
};

interface ErrorBoundaryProps {
  fallback: ReactNode;
  children: ReactNode;
}

interface ErrorBoundaryState {
  hasError: boolean;
}

class CanvasErrorBoundary extends Component<ErrorBoundaryProps, ErrorBoundaryState> {
  state: ErrorBoundaryState = { hasError: false };

  static getDerivedStateFromError(): ErrorBoundaryState {
    return { hasError: true };
  }

  componentDidCatch(_err: Error, _info: ErrorInfo): void {
    // Handled via fallback UI
  }

  render(): ReactNode {
    if (this.state.hasError) {
      return this.props.fallback;
    }
    return this.props.children;
  }
}

export const Controller3D: React.FC<Controller3DProps> = ({
  selectedControl,
  onSelectControl,
  telemetryRef,
  telemetryActivity = 0,
  reducedMotion,
  resetViewSignal,
}) => {
  const [webglReady, setWebglReady] = useState<boolean>(() => detectWebGL2());
  const [contextLost, setContextLost] = useState(false);
  const [modelFailed, setModelFailed] = useState(false);
  const [canvasKey, setCanvasKey] = useState(0);
  const [isHidden, setIsHidden] = useState<boolean>(
    () => typeof document !== 'undefined' && document.hidden
  );
  const canvasDomCleanupRef = useRef<(() => void) | null>(null);

  useEffect(() => {
    if (typeof document === 'undefined') return;
    const onVisibility = () => {
      setIsHidden(document.hidden);
    };
    document.addEventListener('visibilitychange', onVisibility);
    return () => {
      document.removeEventListener('visibilitychange', onVisibility);
    };
  }, []);

  useEffect(() => {
    return () => {
      canvasDomCleanupRef.current?.();
      canvasDomCleanupRef.current = null;
    };
  }, []);

  const handleCreated = useCallback(({ gl }: { gl: THREE.WebGLRenderer }) => {
    canvasDomCleanupRef.current?.();
    const dom = gl.domElement;
    const onLost = (e: Event) => {
      e.preventDefault();
      setContextLost(true);
    };
    const onRestored = () => {
      setContextLost(false);
    };
    dom.addEventListener('webglcontextlost', onLost, false);
    dom.addEventListener('webglcontextrestored', onRestored, false);
    canvasDomCleanupRef.current = () => {
      dom.removeEventListener('webglcontextlost', onLost, false);
      dom.removeEventListener('webglcontextrestored', onRestored, false);
    };
  }, []);

  const retryWebGL = useCallback(() => {
    setContextLost(false);
    setModelFailed(false);
    setWebglReady(detectWebGL2());
    setCanvasKey((k) => k + 1);
  }, []);

  const handleLoadFailed = useCallback(() => {
    setModelFailed(true);
  }, []);

  if (!webglReady || contextLost || modelFailed) {
    return (
      <ControllerFallbackCard
        selectedControl={selectedControl}
        onSelectControl={onSelectControl}
        telemetryRef={telemetryRef}
        onRetryWebGL={retryWebGL}
        reason={
          contextLost
            ? 'WebGL graphics context was interrupted. Click Retry 3D View or use the controls below.'
            : modelFailed
              ? '3D controller model failed to load. Click Retry 3D View or select a control below.'
              : 'Interactive 16-control selector (WebGL2 unavailable in this environment).'
        }
      />
    );
  }

  const fallback = (
    <ControllerFallbackCard
      selectedControl={selectedControl}
      onSelectControl={onSelectControl}
      telemetryRef={telemetryRef}
      onRetryWebGL={retryWebGL}
    />
  );

  return (
    <CanvasErrorBoundary fallback={fallback}>
      <div className="controller-canvas-wrap" data-frameloop={isHidden ? 'never' : 'demand'}>
        <Canvas
          key={canvasKey}
          frameloop={isHidden ? 'never' : 'demand'}
          shadows
          dpr={[1, 1.5]}
          camera={{ position: [0, 0.55, 6.05], fov: 36, near: 0.1, far: 50 }}
          onCreated={handleCreated}
          gl={{ antialias: true, alpha: true, powerPreference: 'default' }}
        >
          <ControllerMeshGroup
            selectedControl={selectedControl}
            onSelectControl={onSelectControl}
            telemetryRef={telemetryRef}
            telemetryActivity={telemetryActivity}
            reducedMotion={reducedMotion}
            resetViewSignal={resetViewSignal}
            isHidden={isHidden}
            onLoadFailed={handleLoadFailed}
          />
        </Canvas>
      </div>
    </CanvasErrorBoundary>
  );
};
