// @ts-expect-error Node built-ins available in Vitest without @types/node
import fs from 'node:fs';
// @ts-expect-error Node built-ins available in Vitest without @types/node
import path from 'node:path';
// @ts-expect-error Node built-ins available in Vitest without @types/node
import { fileURLToPath } from 'node:url';
import { render, screen } from '@testing-library/react';
import * as THREE from 'three';
import { GLTFLoader, GLTFParser } from 'three/examples/jsm/loaders/GLTFLoader.js';
import { describe, expect, it, vi } from 'vitest';
import { XboxSphereIcon } from '../components/Icons';
import {
  createPbrSpecularGlossinessPlugin,
  extractControllerPartsFromScene,
  KHR_MATERIALS_PBR_SPECULAR_GLOSSINESS,
  mergeCompactGeometries,
  registerPbrSpecularGlossinessPlugin,
  splitGeometryIntoIslands,
} from '../utils/controllerGlb';

function makeBoxGeometryAt(x: number, y: number, z: number, size = 0.2): THREE.BufferGeometry {
  const geo = new THREE.BoxGeometry(size, size, size);
  geo.translate(x, y, z);
  return geo;
}

describe('controllerGlb utilities & KHR_materials_pbrSpecularGlossiness plugin', () => {
  it('registers KHR_materials_pbrSpecularGlossiness plugin and converts material params cleanly', async () => {
    const loader = new GLTFLoader();
    registerPbrSpecularGlossinessPlugin(loader);

    const assignTextureMock = vi.fn().mockResolvedValue(undefined);
    const getDependencyMock = vi.fn().mockResolvedValue(new THREE.Texture());

    const fakeParser = {
      json: {
        materials: [
          {
            extensions: {
              [KHR_MATERIALS_PBR_SPECULAR_GLOSSINESS]: {
                diffuseFactor: [0.9, 0.9, 0.9, 1],
                diffuseTexture: { index: 0 },
                glossinessFactor: 0.8,
                specularGlossinessTexture: { index: 1 },
              },
            },
          },
          {},
        ],
      },
      assignTexture: assignTextureMock,
      getDependency: getDependencyMock,
    } as unknown as GLTFParser;

    const plugin = createPbrSpecularGlossinessPlugin(fakeParser);
    expect(plugin.name).toBe(KHR_MATERIALS_PBR_SPECULAR_GLOSSINESS);
    expect(plugin.getMaterialType(0)).toBe(THREE.MeshStandardMaterial);
    expect(plugin.getMaterialType(1)).toBeNull();

    const params: Record<string, unknown> = { metalness: 1.0, roughness: 1.0 };
    await plugin.extendMaterialParams(0, params);

    expect(params.metalness).toBeLessThan(0.2);
    expect(typeof params.roughness).toBe('number');
    expect((params.roughness as number) < 1.0).toBe(true);
    expect(assignTextureMock).toHaveBeenCalledWith(
      params,
      'map',
      { index: 0 },
      THREE.SRGBColorSpace
    );
    expect(getDependencyMock).toHaveBeenCalledWith('texture', 1);
  });

  it('splits disconnected triangle islands and merges compact geometries cleanly', () => {
    const g1 = makeBoxGeometryAt(-1, 0, 0, 0.4);
    const g2 = makeBoxGeometryAt(1, 0, 0, 0.2);
    const combined = mergeCompactGeometries([g1, g2]);

    const islands = splitGeometryIntoIslands(combined, 1e4);
    expect(islands).toHaveLength(2);
    expect(islands[0].triCount).toBe(12);
    expect(islands[1].triCount).toBe(12);

    const centersX = islands.map((i) => i.center.x).sort((a, b) => a - b);
    expect(centersX[0]).toBeCloseTo(-1, 3);
    expect(centersX[1]).toBeCloseTo(1, 3);

    g1.dispose();
    g2.dispose();
    combined.dispose();
    islands.forEach((i) => i.geometry.dispose());
  });

  it('parses the bundled xbox_controller.glb with zero missing-extension warnings and extracts all 16 controls', async () => {
    const currentDir = path.dirname(fileURLToPath(import.meta.url));
    const glbPath = path.resolve(currentDir, '../../public/models/xbox_controller.glb');
    expect(fs.existsSync(glbPath)).toBe(true);

    const buf = fs.readFileSync(glbPath);
    const u8 = new Uint8Array(buf.length);
    u8.set(buf);
    const ab = u8.buffer;

    const origCreateImageBitmap = globalThis.createImageBitmap;
    const origCreateObjectURL = URL.createObjectURL;
    const origRevokeObjectURL = URL.revokeObjectURL;
    globalThis.createImageBitmap = vi
      .fn()
      .mockResolvedValue({ width: 2, height: 2, close: vi.fn() }) as unknown as typeof createImageBitmap;
    URL.createObjectURL = vi.fn().mockReturnValue('blob:mock-texture');
    URL.revokeObjectURL = vi.fn();
    const warnSpy = vi.spyOn(console, 'warn').mockImplementation(() => {});

    try {
      const loader = new GLTFLoader();
      registerPbrSpecularGlossinessPlugin(loader);

      const gltf = await new Promise<{ scene: THREE.Group }>((resolve, reject) => {
        loader.parse(ab, '', resolve, reject);
      });

      expect(warnSpy).not.toHaveBeenCalledWith(
        expect.stringContaining('Unknown extension "KHR_materials_pbrSpecularGlossiness"')
      );

      const extracted = extractControllerPartsFromScene(gltf.scene);

      // All core GLB islands
      expect(extracted.parts.SHELL).not.toBeNull();
      expect(extracted.parts.A).not.toBeNull();
      expect(extracted.parts.B).not.toBeNull();
      expect(extracted.parts.X).not.toBeNull();
      expect(extracted.parts.Y).not.toBeNull();
      expect(extracted.parts.LS).not.toBeNull();
      expect(extracted.parts.RS).not.toBeNull();
      expect(extracted.parts.DPAD).not.toBeNull();
      expect(extracted.parts.BACK).not.toBeNull();
      expect(extracted.parts.START).not.toBeNull();
      expect(extracted.parts.GUIDE).not.toBeNull();

      // Contoured shoulder patches for LB, RB, LT, RT
      expect(extracted.shoulders.LB).not.toBeNull();
      expect(extracted.shoulders.RB).not.toBeNull();
      expect(extracted.shoulders.LT).not.toBeNull();
      expect(extracted.shoulders.RT).not.toBeNull();

      // Normalized studio dimensions & spatial invariants
      const size = extracted.bounds.getSize(new THREE.Vector3());
      expect(size.x).toBeCloseTo(3.9, 1);

      expect(extracted.parts.Y!.pivot.y).toBeGreaterThan(extracted.parts.A!.pivot.y);
      expect(extracted.parts.B!.pivot.x).toBeGreaterThan(extracted.parts.X!.pivot.x);
      expect(extracted.parts.LS!.pivot.x).toBeLessThan(0);
      expect(extracted.parts.RS!.pivot.x).toBeGreaterThan(0);
      expect(extracted.parts.BACK!.pivot.x).toBeLessThan(0);
      expect(extracted.parts.START!.pivot.x).toBeGreaterThan(0);
      expect(extracted.shoulders.LB!.pivot.x).toBeLessThan(0);
      expect(extracted.shoulders.RB!.pivot.x).toBeGreaterThan(0);
      expect(extracted.shoulders.LT!.pivot.z).toBeLessThan(extracted.shoulders.LB!.pivot.z);
      expect(extracted.shoulders.RT!.pivot.z).toBeLessThan(extracted.shoulders.RB!.pivot.z);

      expect(() => extracted.dispose()).not.toThrow();
    } finally {
      warnSpy.mockRestore();
      URL.createObjectURL = origCreateObjectURL;
      URL.revokeObjectURL = origRevokeObjectURL;
      if (origCreateImageBitmap) {
        globalThis.createImageBitmap = origCreateImageBitmap;
      } else {
        delete (globalThis as Record<string, unknown>).createImageBitmap;
      }
    }
  });
});

describe('XboxSphereIcon', () => {
  it('renders an authentic vector Xbox green sphere logo with sweeping X curves', () => {
    const { container } = render(<XboxSphereIcon size={30} className="brand-logo" />);
    const svg = screen.getByTestId('xbox-sphere-logo');
    expect(svg).toBeInTheDocument();
    expect(svg).toHaveAttribute('width', '30');
    expect(svg).toHaveAttribute('height', '30');
    expect(container.innerHTML).toContain('#107C10');
    expect(container.innerHTML).toContain('#22C55E');
    expect(container.querySelector('clipPath')).not.toBeNull();
    expect(container.querySelector('path')).not.toBeNull();
  });
});
