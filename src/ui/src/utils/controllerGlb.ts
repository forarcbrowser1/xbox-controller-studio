import * as THREE from 'three';
import type { GLTFLoader, GLTFParser } from 'three/examples/jsm/loaders/GLTFLoader.js';

export type GlbPartName =
  | 'A'
  | 'B'
  | 'X'
  | 'Y'
  | 'LB'
  | 'RB'
  | 'LT'
  | 'RT'
  | 'LS'
  | 'RS'
  | 'DPAD'
  | 'BACK'
  | 'START'
  | 'GUIDE'
  | 'SHELL';

export type ShoulderId = 'LB' | 'RB' | 'LT' | 'RT';

export interface GeometryIsland {
  geometry: THREE.BufferGeometry;
  triCount: number;
  min: THREE.Vector3;
  max: THREE.Vector3;
  center: THREE.Vector3;
  size: THREE.Vector3;
  normal: THREE.Vector3;
}

export interface ExtractedSubMesh {
  name: GlbPartName;
  geometry: THREE.BufferGeometry;
  pivot: THREE.Vector3;
  normal: THREE.Vector3;
  center: THREE.Vector3;
  size: THREE.Vector3;
  maxLocalZ: number;
}

export interface ShoulderPatch {
  id: ShoulderId;
  geometry: THREE.BufferGeometry;
  pivot: THREE.Vector3;
  center: THREE.Vector3;
  size: THREE.Vector3;
}

export interface ExtractedControllerModel {
  parts: Record<GlbPartName, ExtractedSubMesh | null>;
  shoulders: Record<ShoulderId, ShoulderPatch | null>;
  baseMaterial: THREE.MeshStandardMaterial;
  textures: THREE.Texture[];
  bounds: THREE.Box3;
  dispose: () => void;
}

interface SpecGlossExtensionDef {
  diffuseFactor?: [number, number, number, number];
  diffuseTexture?: { index: number; texCoord?: number };
  specularFactor?: [number, number, number];
  glossinessFactor?: number;
  specularGlossinessTexture?: { index: number; texCoord?: number };
}

export const KHR_MATERIALS_PBR_SPECULAR_GLOSSINESS = 'KHR_materials_pbrSpecularGlossiness';

function convertSpecGlossToRoughnessTexture(
  sgTex: THREE.Texture | null | undefined,
  glossinessFactor: number
): THREE.CanvasTexture | null {
  if (!sgTex || typeof document === 'undefined') return null;
  const img = sgTex.image as
    | { width?: number; height?: number; naturalWidth?: number; naturalHeight?: number }
    | undefined;
  const width = img?.width ?? img?.naturalWidth ?? 0;
  const height = img?.height ?? img?.naturalHeight ?? 0;
  if (!img || width <= 0 || height <= 0) return null;

  const canvas = document.createElement('canvas');
  canvas.width = width;
  canvas.height = height;
  const ctx = canvas.getContext('2d');
  if (!ctx) return null;

  try {
    ctx.drawImage(img as CanvasImageSource, 0, 0, width, height);
    const imageData = ctx.getImageData(0, 0, width, height);
    const data = imageData.data;
    for (let i = 0; i < data.length; i += 4) {
      const gloss = (data[i + 3] / 255) * glossinessFactor;
      const roughnessByte = Math.max(12, Math.min(242, Math.round((1 - gloss) * 255)));
      data[i] = roughnessByte;
      data[i + 1] = roughnessByte;
      data[i + 2] = roughnessByte;
      data[i + 3] = 255;
    }
    ctx.putImageData(imageData, 0, 0);
  } catch {
    return null;
  }

  const roughnessTex = new THREE.CanvasTexture(canvas);
  roughnessTex.flipY = sgTex.flipY;
  roughnessTex.wrapS = sgTex.wrapS;
  roughnessTex.wrapT = sgTex.wrapT;
  roughnessTex.colorSpace = THREE.NoColorSpace;
  roughnessTex.needsUpdate = true;
  return roughnessTex;
}

/**
 * Registers a clean KHR_materials_pbrSpecularGlossiness plugin on GLTFLoader
 * (removed from core three@0.170.0) that converts diffuse + specular/glossiness
 * into Three.js MeshStandardMaterial parameters.
 */
export function createPbrSpecularGlossinessPlugin(parser: GLTFParser) {
  return {
    name: KHR_MATERIALS_PBR_SPECULAR_GLOSSINESS,

    getMaterialType(materialIndex: number): typeof THREE.MeshStandardMaterial | null {
      const materialDef = parser.json.materials?.[materialIndex];
      if (!materialDef?.extensions?.[KHR_MATERIALS_PBR_SPECULAR_GLOSSINESS]) {
        return null;
      }
      return THREE.MeshStandardMaterial;
    },

    extendMaterialParams(
      materialIndex: number,
      materialParams: Record<string, unknown>
    ): Promise<void> {
      const materialDef = parser.json.materials?.[materialIndex];
      const sg = materialDef?.extensions?.[KHR_MATERIALS_PBR_SPECULAR_GLOSSINESS] as
        | SpecGlossExtensionDef
        | undefined;
      if (!sg) {
        return Promise.resolve();
      }

      const color = new THREE.Color(1, 1, 1);
      let opacity = 1.0;
      if (Array.isArray(sg.diffuseFactor)) {
        const [r = 1, g = 1, b = 1, a = 1] = sg.diffuseFactor;
        color.setRGB(r, g, b, THREE.LinearSRGBColorSpace);
        opacity = a;
      }
      materialParams.color = color;
      materialParams.opacity = opacity;

      const glossFactor = typeof sg.glossinessFactor === 'number' ? sg.glossinessFactor : 1.0;
      // Override GLTFLoader's default metalness=1.0 / roughness=1.0 for dielectric plastics
      materialParams.metalness = 0.08;
      materialParams.roughness = THREE.MathUtils.clamp(1.0 - glossFactor * 0.55, 0.16, 0.86);

      const pending: Promise<unknown>[] = [];

      if (sg.diffuseTexture) {
        pending.push(
          parser.assignTexture(
            materialParams,
            'map',
            sg.diffuseTexture,
            THREE.SRGBColorSpace
          )
        );
      }

      if (sg.specularGlossinessTexture) {
        pending.push(
          parser
            .getDependency('texture', sg.specularGlossinessTexture.index)
            .then((sgTex: THREE.Texture | null | undefined) => {
              const roughnessMap = convertSpecGlossToRoughnessTexture(sgTex, glossFactor);
              if (roughnessMap) {
                materialParams.roughnessMap = roughnessMap;
                materialParams.roughness = 0.94;
              }
            })
            .catch(() => undefined)
        );
      }

      return Promise.all(pending).then(() => undefined);
    },
  };
}

export function registerPbrSpecularGlossinessPlugin(loader: GLTFLoader): GLTFLoader {
  return loader.register((parser) => createPbrSpecularGlossinessPlugin(parser));
}

function quantKey(x: number, y: number, z: number, scale: number): string {
  const qx = Math.round(x * scale) || 0;
  const qy = Math.round(y * scale) || 0;
  const qz = Math.round(z * scale) || 0;
  return `${qx}_${qy}_${qz}`;
}

function buildCompactGeometry(
  posAttr: THREE.BufferAttribute | THREE.InterleavedBufferAttribute,
  normAttr: THREE.BufferAttribute | THREE.InterleavedBufferAttribute | undefined,
  uvAttr: THREE.BufferAttribute | THREE.InterleavedBufferAttribute | undefined,
  indexArr: ArrayLike<number> | null,
  triIndices: number[]
): {
  geometry: THREE.BufferGeometry;
  min: THREE.Vector3;
  max: THREE.Vector3;
  normal: THREE.Vector3;
} {
  const vertRemap = new Map<number, number>();
  const outIndices = new Uint32Array(triIndices.length * 3);
  const srcVertices: number[] = [];

  for (let t = 0; t < triIndices.length; t++) {
    const tri = triIndices[t];
    for (let k = 0; k < 3; k++) {
      const oldVi = indexArr ? indexArr[tri * 3 + k] : tri * 3 + k;
      let newVi = vertRemap.get(oldVi);
      if (newVi === undefined) {
        newVi = srcVertices.length;
        vertRemap.set(oldVi, newVi);
        srcVertices.push(oldVi);
      }
      outIndices[t * 3 + k] = newVi;
    }
  }

  const vCount = srcVertices.length;
  const outPos = new Float32Array(vCount * 3);
  const outNorm = normAttr ? new Float32Array(vCount * 3) : null;
  const outUv = uvAttr ? new Float32Array(vCount * 2) : null;

  const min = new THREE.Vector3(Infinity, Infinity, Infinity);
  const max = new THREE.Vector3(-Infinity, -Infinity, -Infinity);
  const frontNormSum = new THREE.Vector3();
  const allNormSum = new THREE.Vector3();

  for (let i = 0; i < vCount; i++) {
    const src = srcVertices[i];
    const x = posAttr.getX(src);
    const y = posAttr.getY(src);
    const z = posAttr.getZ(src);
    outPos[i * 3] = x;
    outPos[i * 3 + 1] = y;
    outPos[i * 3 + 2] = z;

    if (x < min.x) min.x = x;
    if (y < min.y) min.y = y;
    if (z < min.z) min.z = z;
    if (x > max.x) max.x = x;
    if (y > max.y) max.y = y;
    if (z > max.z) max.z = z;

    if (outNorm && normAttr) {
      const nx = normAttr.getX(src);
      const ny = normAttr.getY(src);
      const nz = normAttr.getZ(src);
      outNorm[i * 3] = nx;
      outNorm[i * 3 + 1] = ny;
      outNorm[i * 3 + 2] = nz;
      allNormSum.x += nx;
      allNormSum.y += ny;
      allNormSum.z += nz;
      if (nz > 0.25) {
        frontNormSum.x += nx;
        frontNormSum.y += ny;
        frontNormSum.z += nz;
      }
    }

    if (outUv && uvAttr) {
      outUv[i * 2] = uvAttr.getX(src);
      outUv[i * 2 + 1] = uvAttr.getY(src);
    }
  }

  const geo = new THREE.BufferGeometry();
  geo.setAttribute('position', new THREE.BufferAttribute(outPos, 3));
  if (outNorm) {
    geo.setAttribute('normal', new THREE.BufferAttribute(outNorm, 3));
  }
  if (outUv) {
    geo.setAttribute('uv', new THREE.BufferAttribute(outUv, 2));
  }

  const finalIndex = vCount <= 65535 ? new Uint16Array(outIndices) : outIndices;
  geo.setIndex(new THREE.BufferAttribute(finalIndex, 1));
  if (!outNorm) {
    geo.computeVertexNormals();
  }
  geo.computeBoundingBox();
  geo.computeBoundingSphere();

  const avgNormal =
    frontNormSum.lengthSq() > 1e-6
      ? frontNormSum.normalize()
      : allNormSum.lengthSq() > 1e-6
        ? allNormSum.normalize()
        : new THREE.Vector3(0, 0, 1);

  return { geometry: geo, min, max, normal: avgNormal };
}

/**
 * Splits a BufferGeometry into connected triangle islands by welding quantized vertex positions.
 */
export function splitGeometryIntoIslands(
  geometry: THREE.BufferGeometry,
  quantScale = 1e5
): GeometryIsland[] {
  const posAttr = geometry.getAttribute('position');
  if (!posAttr || posAttr.count === 0) return [];

  const normAttr = geometry.getAttribute('normal');
  const uvAttr = geometry.getAttribute('uv');
  const indexAttr = geometry.getIndex();
  const indexArr = indexAttr ? indexAttr.array : null;
  const vertCount = posAttr.count;
  const triCount = indexArr ? Math.floor(indexArr.length / 3) : Math.floor(vertCount / 3);
  if (triCount === 0) return [];

  const vertGroup = new Int32Array(vertCount);
  let nextGroupId = 0;

  if (quantScale <= 0) {
    nextGroupId = vertCount;
    for (let i = 0; i < vertCount; i++) {
      vertGroup[i] = i;
    }
  } else {
    const keyToGroup = new Map<string, number>();
    for (let i = 0; i < vertCount; i++) {
      const key = quantKey(posAttr.getX(i), posAttr.getY(i), posAttr.getZ(i), quantScale);
      let gid = keyToGroup.get(key);
      if (gid === undefined) {
        gid = nextGroupId++;
        keyToGroup.set(key, gid);
      }
      vertGroup[i] = gid;
    }
  }

  const parent = new Int32Array(nextGroupId);
  for (let i = 0; i < nextGroupId; i++) parent[i] = i;

  const find = (x: number): number => {
    while (parent[x] !== x) {
      parent[x] = parent[parent[x]];
      x = parent[x];
    }
    return x;
  };
  const unite = (a: number, b: number) => {
    const ra = find(a);
    const rb = find(b);
    if (ra !== rb) parent[rb] = ra;
  };

  for (let t = 0; t < triCount; t++) {
    const i0 = indexArr ? indexArr[t * 3] : t * 3;
    const i1 = indexArr ? indexArr[t * 3 + 1] : t * 3 + 1;
    const i2 = indexArr ? indexArr[t * 3 + 2] : t * 3 + 2;
    unite(vertGroup[i0], vertGroup[i1]);
    unite(vertGroup[i0], vertGroup[i2]);
  }

  const islandTris = new Map<number, number[]>();
  for (let t = 0; t < triCount; t++) {
    const i0 = indexArr ? indexArr[t * 3] : t * 3;
    const root = find(vertGroup[i0]);
    let list = islandTris.get(root);
    if (!list) {
      list = [];
      islandTris.set(root, list);
    }
    list.push(t);
  }

  const result: GeometryIsland[] = [];
  for (const tris of islandTris.values()) {
    const built = buildCompactGeometry(posAttr, normAttr, uvAttr, indexArr, tris);
    const center = new THREE.Vector3().addVectors(built.min, built.max).multiplyScalar(0.5);
    const size = new THREE.Vector3().subVectors(built.max, built.min);
    result.push({
      geometry: built.geometry,
      triCount: tris.length,
      min: built.min,
      max: built.max,
      center,
      size,
      normal: built.normal,
    });
  }

  result.sort((a, b) => b.triCount - a.triCount);
  return result;
}

export function mergeCompactGeometries(geometries: THREE.BufferGeometry[]): THREE.BufferGeometry {
  if (geometries.length === 0) {
    return new THREE.BufferGeometry();
  }
  if (geometries.length === 1) {
    return geometries[0].clone();
  }

  let totalVerts = 0;
  let totalIndices = 0;
  let hasNorm = true;
  let hasUv = true;

  for (const g of geometries) {
    const pos = g.getAttribute('position');
    if (!pos) continue;
    totalVerts += pos.count;
    const idx = g.getIndex();
    totalIndices += idx ? idx.count : pos.count;
    if (!g.getAttribute('normal')) hasNorm = false;
    if (!g.getAttribute('uv')) hasUv = false;
  }

  const positions = new Float32Array(totalVerts * 3);
  const normals = hasNorm ? new Float32Array(totalVerts * 3) : null;
  const uvs = hasUv ? new Float32Array(totalVerts * 2) : null;
  const indices = new Uint32Array(totalIndices);

  let vOffset = 0;
  let iOffset = 0;

  for (const g of geometries) {
    const pos = g.getAttribute('position');
    if (!pos) continue;
    const count = pos.count;
    const norm = g.getAttribute('normal');
    const uv = g.getAttribute('uv');

    for (let i = 0; i < count; i++) {
      positions[(vOffset + i) * 3] = pos.getX(i);
      positions[(vOffset + i) * 3 + 1] = pos.getY(i);
      positions[(vOffset + i) * 3 + 2] = pos.getZ(i);
      if (normals && norm) {
        normals[(vOffset + i) * 3] = norm.getX(i);
        normals[(vOffset + i) * 3 + 1] = norm.getY(i);
        normals[(vOffset + i) * 3 + 2] = norm.getZ(i);
      }
      if (uvs && uv) {
        uvs[(vOffset + i) * 2] = uv.getX(i);
        uvs[(vOffset + i) * 2 + 1] = uv.getY(i);
      }
    }

    const idx = g.getIndex();
    if (idx) {
      for (let i = 0; i < idx.count; i++) {
        indices[iOffset + i] = idx.getX(i) + vOffset;
      }
      iOffset += idx.count;
    } else {
      for (let i = 0; i < count; i++) {
        indices[iOffset + i] = vOffset + i;
      }
      iOffset += count;
    }
    vOffset += count;
  }

  const merged = new THREE.BufferGeometry();
  merged.setAttribute('position', new THREE.BufferAttribute(positions, 3));
  if (normals) merged.setAttribute('normal', new THREE.BufferAttribute(normals, 3));
  if (uvs) merged.setAttribute('uv', new THREE.BufferAttribute(uvs, 2));
  merged.setIndex(
    new THREE.BufferAttribute(totalVerts <= 65535 ? new Uint16Array(indices) : indices, 1)
  );
  if (!normals) merged.computeVertexNormals();
  merged.computeBoundingBox();
  merged.computeBoundingSphere();
  return merged;
}

function recenterGeometry(geometry: THREE.BufferGeometry, pivot: THREE.Vector3): void {
  geometry.translate(-pivot.x, -pivot.y, -pivot.z);
  geometry.computeBoundingBox();
  geometry.computeBoundingSphere();
}

function buildSubMesh(
  name: GlbPartName,
  islands: GeometryIsland[],
  pivotOverride?: THREE.Vector3
): ExtractedSubMesh | null {
  if (islands.length === 0) return null;
  const merged = mergeCompactGeometries(islands.map((isl) => isl.geometry));
  merged.computeBoundingBox();
  const box = merged.boundingBox!;
  const center = new THREE.Vector3();
  const size = new THREE.Vector3();
  box.getCenter(center);
  box.getSize(size);

  const pivot = pivotOverride ? pivotOverride.clone() : center.clone();
  recenterGeometry(merged, pivot);

  const normalSum = new THREE.Vector3();
  for (const isl of islands) {
    normalSum.addScaledVector(isl.normal, isl.triCount);
  }
  const normal =
    normalSum.lengthSq() > 1e-6 ? normalSum.normalize() : new THREE.Vector3(0, 0, 1);

  return {
    name,
    geometry: merged,
    pivot,
    normal,
    center,
    size,
    maxLocalZ: box.max.z - pivot.z,
  };
}

/**
 * Normalizes a loaded GLTF scene (baking node world transforms, centering,
 * aligning the controller face upright to +Z, scaling to studio width),
 * splits its connected islands into interactive controller controls, and
 * extracts contoured shoulder patches for LB/RB/LT/RT.
 */
export function extractControllerPartsFromScene(scene: THREE.Object3D): ExtractedControllerModel {
  scene.updateMatrixWorld(true);

  const bakedGeos: THREE.BufferGeometry[] = [];
  let sourceMaterial: THREE.MeshStandardMaterial | null = null;
  const textures = new Set<THREE.Texture>();

  scene.traverse((obj) => {
    const mesh = obj as THREE.Mesh;
    if (!mesh.isMesh || !mesh.geometry) return;

    const cloned = mesh.geometry.clone();
    cloned.applyMatrix4(mesh.matrixWorld);
    bakedGeos.push(cloned);

    const mats = Array.isArray(mesh.material) ? mesh.material : [mesh.material];
    for (const mat of mats) {
      if (!mat) continue;
      if (!sourceMaterial && (mat as THREE.MeshStandardMaterial).isMeshStandardMaterial) {
        sourceMaterial = mat as THREE.MeshStandardMaterial;
      }
      const std = mat as THREE.MeshStandardMaterial;
      if (std.map) textures.add(std.map);
      if (std.roughnessMap) textures.add(std.roughnessMap);
      if (std.normalMap) textures.add(std.normalMap);
      if (std.aoMap) textures.add(std.aoMap);
      if (std.emissiveMap) textures.add(std.emissiveMap);
    }
  });

  const baseMaterial = sourceMaterial
    ? (sourceMaterial as THREE.MeshStandardMaterial).clone()
    : new THREE.MeshStandardMaterial({
        color: '#20242b',
        roughness: 0.55,
        metalness: 0.1,
      });

  const combinedGeo = mergeCompactGeometries(bakedGeos);
  for (const g of bakedGeos) g.dispose();

  combinedGeo.computeBoundingBox();
  const rawBox = combinedGeo.boundingBox ?? new THREE.Box3();
  const rawCenter = new THREE.Vector3();
  const rawSize = new THREE.Vector3();
  rawBox.getCenter(rawCenter);
  rawBox.getSize(rawSize);

  // Center at origin
  combinedGeo.translate(-rawCenter.x, -rawCenter.y, -rawCenter.z);

  // Align controller front face upright toward +Z (node_id62_0 has ~18.4 deg backward tilt)
  if (rawSize.x > 0.001) {
    const preIslands = splitGeometryIntoIslands(combinedGeo, 1e4 / Math.max(0.1, rawSize.x));
    const tiltSamples: THREE.Vector3[] = [];
    for (const isl of preIslands) {
      if (isl.triCount >= 400 && isl.triCount <= 2500 && isl.normal.z > 0.75) {
        tiltSamples.push(isl.normal.clone());
      }
      isl.geometry.dispose();
    }
    let tiltRad = 0;
    if (tiltSamples.length > 0) {
      const avg = new THREE.Vector3();
      for (const n of tiltSamples) avg.add(n);
      avg.normalize();
      const angle = Math.atan2(avg.y, avg.z);
      if (Math.abs(angle) > 0.05 && Math.abs(angle) < 0.65) {
        tiltRad = angle;
      }
    }
    if (tiltRad !== 0) {
      combinedGeo.rotateX(tiltRad);
    }

    // Uniform scale so controller spans ~3.90 units wide for studio camera framing
    const scale = 3.9 / rawSize.x;
    combinedGeo.scale(scale, scale, scale);
  }

  combinedGeo.computeBoundingBox();
  const bounds = (combinedGeo.boundingBox ?? new THREE.Box3()).clone();

  const islands = splitGeometryIntoIslands(combinedGeo, 1e5);
  combinedGeo.dispose();

  // Classify islands into canonical controller parts
  const assigned = new Set<GeometryIsland>();

  const dpadCandidates = islands.filter(
    (isl) =>
      isl.triCount >= 2000 &&
      isl.center.x >= -0.85 &&
      isl.center.x <= -0.15 &&
      isl.center.y >= -0.45 &&
      isl.center.y <= 0.25 &&
      isl.center.z > 0.2 &&
      isl.size.x < 1.0
  );
  dpadCandidates.forEach((isl) => assigned.add(isl));

  const lsCandidates = islands.filter(
    (isl) =>
      !assigned.has(isl) &&
      isl.triCount >= 200 &&
      isl.triCount <= 2500 &&
      isl.center.x >= -1.35 &&
      isl.center.x <= -0.65 &&
      isl.center.y >= 0.2 &&
      isl.center.y <= 0.85 &&
      isl.center.z > 0.3 &&
      isl.size.x < 0.85
  );
  lsCandidates.forEach((isl) => assigned.add(isl));

  const rsCandidates = islands.filter(
    (isl) =>
      !assigned.has(isl) &&
      isl.triCount >= 200 &&
      isl.triCount <= 2500 &&
      isl.center.x >= 0.18 &&
      isl.center.x <= 0.85 &&
      isl.center.y >= -0.4 &&
      isl.center.y <= 0.25 &&
      isl.center.z > 0.3 &&
      isl.size.x < 0.85
  );
  rsCandidates.forEach((isl) => assigned.add(isl));

  const faceCandidates = islands.filter(
    (isl) =>
      !assigned.has(isl) &&
      isl.triCount >= 400 &&
      isl.triCount <= 2000 &&
      isl.center.x > 0.55 &&
      isl.center.y > 0.1 &&
      isl.center.z > 0.3 &&
      isl.size.x < 0.4 &&
      isl.size.y < 0.4
  );
  let aIsl: GeometryIsland[] = [];
  let bIsl: GeometryIsland[] = [];
  let xIsl: GeometryIsland[] = [];
  let yIsl: GeometryIsland[] = [];
  if (faceCandidates.length >= 4) {
    const top4 = [...faceCandidates].slice(0, 4);
    const byY = [...top4].sort((a, b) => a.center.y - b.center.y);
    aIsl = [byY[0]];
    yIsl = [byY[3]];
    const middle2 = [byY[1], byY[2]].sort((a, b) => a.center.x - b.center.x);
    xIsl = [middle2[0]];
    bIsl = [middle2[1]];
    top4.forEach((isl) => assigned.add(isl));
  }

  const sysCandidates = islands.filter(
    (isl) =>
      !assigned.has(isl) &&
      isl.triCount >= 300 &&
      isl.triCount <= 1500 &&
      isl.center.x >= -0.5 &&
      isl.center.x <= 0.5 &&
      isl.center.y >= 0.35 &&
      isl.center.y <= 0.72 &&
      isl.center.z > 0.3 &&
      isl.size.x < 0.3
  );
  const backIsl = sysCandidates.filter((isl) => isl.center.x < 0);
  const startIsl = sysCandidates.filter((isl) => isl.center.x > 0);
  backIsl.forEach((isl) => assigned.add(isl));
  startIsl.forEach((isl) => assigned.add(isl));

  const guideCandidates = islands.filter(
    (isl) =>
      !assigned.has(isl) &&
      isl.triCount >= 200 &&
      isl.triCount <= 1500 &&
      isl.center.x >= -0.2 &&
      isl.center.x <= 0.2 &&
      isl.center.y >= 0.75 &&
      isl.center.y <= 1.08 &&
      isl.center.z > 0.35 &&
      isl.size.x < 0.45
  );
  guideCandidates.forEach((isl) => assigned.add(isl));

  const preShellCandidates = islands.filter((isl) => !assigned.has(isl));
  const rawShellGeo = mergeCompactGeometries(preShellCandidates.map((isl) => isl.geometry));
  const rawShellIslands = splitGeometryIntoIslands(rawShellGeo, 0);
  rawShellGeo.dispose();

  const shellAssigned = new Set<GeometryIsland>();

  const lbCandidates = rawShellIslands.filter(
    (isl) =>
      isl.triCount >= 400 &&
      isl.triCount <= 1500 &&
      isl.center.x >= -1.45 &&
      isl.center.x <= -0.50 &&
      isl.center.y >= 0.90 &&
      isl.center.y <= 1.38 &&
      isl.center.z >= 0.02 &&
      isl.center.z <= 0.52
  );
  lbCandidates.forEach((isl) => shellAssigned.add(isl));

  const rbCandidates = rawShellIslands.filter(
    (isl) =>
      !shellAssigned.has(isl) &&
      isl.triCount >= 400 &&
      isl.triCount <= 1500 &&
      isl.center.x >= 0.50 &&
      isl.center.x <= 1.45 &&
      isl.center.y >= 0.90 &&
      isl.center.y <= 1.38 &&
      isl.center.z >= 0.02 &&
      isl.center.z <= 0.52
  );
  rbCandidates.forEach((isl) => shellAssigned.add(isl));

  const ltCandidates = rawShellIslands.filter(
    (isl) =>
      !shellAssigned.has(isl) &&
      isl.triCount >= 350 &&
      isl.triCount <= 1200 &&
      isl.center.x >= -1.45 &&
      isl.center.x <= -0.60 &&
      isl.center.y >= 0.85 &&
      isl.center.y <= 1.38 &&
      isl.center.z >= -0.58 &&
      isl.center.z < 0.02
  );
  ltCandidates.forEach((isl) => shellAssigned.add(isl));

  const rtCandidates = rawShellIslands.filter(
    (isl) =>
      !shellAssigned.has(isl) &&
      isl.triCount >= 350 &&
      isl.triCount <= 1200 &&
      isl.center.x >= 0.60 &&
      isl.center.x <= 1.45 &&
      isl.center.y >= 0.85 &&
      isl.center.y <= 1.38 &&
      isl.center.z >= -0.58 &&
      isl.center.z < 0.02
  );
  rtCandidates.forEach((isl) => shellAssigned.add(isl));

  const shellCandidates = rawShellIslands.filter((isl) => !shellAssigned.has(isl));

  const lsPivot =
    lsCandidates.length > 0
      ? new THREE.Vector3(
          lsCandidates[0].center.x,
          lsCandidates[0].center.y,
          Math.min(...lsCandidates.map((i) => i.min.z)) + 0.06
        )
      : undefined;
  const rsPivot =
    rsCandidates.length > 0
      ? new THREE.Vector3(
          rsCandidates[0].center.x,
          rsCandidates[0].center.y,
          Math.min(...rsCandidates.map((i) => i.min.z)) + 0.06
        )
      : undefined;
  const dpadPivot =
    dpadCandidates.length > 0
      ? new THREE.Vector3(
          dpadCandidates[0].center.x,
          dpadCandidates[0].center.y,
          dpadCandidates[0].center.z - 0.02
        )
      : undefined;

  const ltPivot =
    ltCandidates.length > 0
      ? new THREE.Vector3(
          ltCandidates[0].center.x,
          Math.max(...ltCandidates.map((i) => i.max.y)) - 0.04,
          Math.max(...ltCandidates.map((i) => i.max.z)) - 0.04
        )
      : undefined;
  const rtPivot =
    rtCandidates.length > 0
      ? new THREE.Vector3(
          rtCandidates[0].center.x,
          Math.max(...rtCandidates.map((i) => i.max.y)) - 0.04,
          Math.max(...rtCandidates.map((i) => i.max.z)) - 0.04
        )
      : undefined;

  const lbPart = buildSubMesh('LB', lbCandidates);
  const rbPart = buildSubMesh('RB', rbCandidates);
  const ltPart = buildSubMesh('LT', ltCandidates, ltPivot);
  const rtPart = buildSubMesh('RT', rtCandidates, rtPivot);

  const shellPart = buildSubMesh('SHELL', shellCandidates, new THREE.Vector3(0, 0, 0));

  const parts: Record<GlbPartName, ExtractedSubMesh | null> = {
    A: buildSubMesh('A', aIsl),
    B: buildSubMesh('B', bIsl),
    X: buildSubMesh('X', xIsl),
    Y: buildSubMesh('Y', yIsl),
    LB: lbPart,
    RB: rbPart,
    LT: ltPart,
    RT: rtPart,
    LS: buildSubMesh('LS', lsCandidates, lsPivot),
    RS: buildSubMesh('RS', rsCandidates, rsPivot),
    DPAD: buildSubMesh('DPAD', dpadCandidates, dpadPivot),
    BACK: buildSubMesh('BACK', backIsl),
    START: buildSubMesh('START', startIsl),
    GUIDE: buildSubMesh('GUIDE', guideCandidates),
    SHELL: shellPart,
  };

  for (const isl of islands) {
    isl.geometry.dispose();
  }
  for (const isl of rawShellIslands) {
    isl.geometry.dispose();
  }

  const toShoulderPatch = (id: ShoulderId, sub: ExtractedSubMesh | null): ShoulderPatch | null =>
    sub
      ? {
          id,
          geometry: sub.geometry,
          pivot: sub.pivot,
          center: sub.center,
          size: sub.size,
        }
      : null;

  const shoulders: Record<ShoulderId, ShoulderPatch | null> = {
    LB: toShoulderPatch('LB', lbPart),
    RB: toShoulderPatch('RB', rbPart),
    LT: toShoulderPatch('LT', ltPart),
    RT: toShoulderPatch('RT', rtPart),
  };

  const textureList = Array.from(textures);

  const dispose = () => {
    (Object.values(parts) as Array<ExtractedSubMesh | null>).forEach((p) => {
      p?.geometry.dispose();
    });
    baseMaterial.dispose();
    textureList.forEach((t) => t.dispose());
  };

  return {
    parts,
    shoulders,
    baseMaterial,
    textures: textureList,
    bounds,
    dispose,
  };
}
