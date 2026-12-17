import { describe, expect, it } from 'vitest';
import { Streebog, streebog } from './streebog';

const hex = (bytes: Uint8Array): string => [...bytes].map((b) => b.toString(16).padStart(2, '0')).join('');
const text = (value: string): Uint8Array => new TextEncoder().encode(value);
const M1 = '012345678901234567890123456789012345678901234567890123456789012';

describe('ГОСТ Р 34.11-2012', () => {
  it('пример 1 стандарта (63 байта)', () => {
    expect(hex(streebog(text(M1), 512))).toBe('1b54d01a4af5b9d5cc3d86d68d285462b19abc2475222f35c085122be4ba1ffa00ad30f8767b3a82384c6574f024c311e2a481332b08ef7f41797891c1646f48');
    expect(hex(streebog(text(M1), 256))).toBe('9d151eefd8590b89daa6ba6cb74af9275dd051026bb149a452fd84e5e57b5500');
  });

  it('пустое сообщение', () => {
    expect(hex(streebog(new Uint8Array(0), 256))).toBe('3f539a213e97c802cc229d474c6aa32a825a360b2a933a949fd925208d9ce1bb');
    expect(hex(streebog(new Uint8Array(0), 512))).toBe('8e945da209aa869f0455928529bcae4679e9873ab707b55315f56ceb98bef0a7362f715528356ee83cda5f2aac4c6ad2ba3a715c1bcd81cb8e9f90bf4c1c1a8a');
  });

  it('совпадает с КриптоПро CSP на блоках 64, 128 и 1000 байт', () => {
    const data = new Uint8Array(1000).map((_, i) => (i * 31 + 7) & 0xff);
    const expected: Record<number, [string, string]> = {
      64: ['ff1b7926d7dbed985e429f60e389adf4e12aa0f99c05afb4311a1e20b6e8cfa4', '90992e89440796ee58f3b1b4680b5fa2bb6bacbc88c155c6896258d8dadad74da244834b4a98414ae2c31b48585cd43e98131e0f643d8fe8c824d9ec75c6afea'],
      128: ['7047359f23ea7d850595d34cc3b94168219d1192022ffb6444d45d1f9f32826e', '53e7a8a80d6932c9c9054eefca9f560d7c65d4bbdb4d4f946277d2ccad0a3d18df26f37cc644b3a0a25e3b795e694608df2a409c64e6f60392277c4203c8797d'],
      1000: ['2e9e9b482551966560ee9eace921cf3d6000ed04f8f9e93fdb2d80c208f2eae0', '69872bb0e58690506f7ca3299b5e2bf2cebc552075bf0c415dc266c4ac9be6e962f5c4be936004ba92a3e4ae8bb0d7c01de311b41027e582ea52e30f61665fa0'],
    };
    for (const [length, [h256, h512]] of Object.entries(expected)) {
      expect(hex(streebog(data.subarray(0, +length), 256))).toBe(h256);
      expect(hex(streebog(data.subarray(0, +length), 512))).toBe(h512);
    }
  });

  it('по частям - так же, как целиком', () => {
    const data = new Uint8Array(1000).map((_, i) => (i * 31 + 7) & 0xff);
    for (const size of [256, 512] as const) {
      const whole = hex(streebog(data, size));
      for (const step of [1, 63, 64, 65, 128, 333]) {
        const hash = new Streebog(size);
        for (let i = 0; i < data.length; i += step) hash.update(data.subarray(i, i + step));
        expect(hex(hash.digest())).toBe(whole);
      }
      expect(hex(streebog(data.subarray(0, 64), size))).toBe(hex(new Streebog(size).update(data.subarray(0, 64)).digest()));
    }
  });
});
