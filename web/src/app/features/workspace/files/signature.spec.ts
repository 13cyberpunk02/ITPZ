import { describe, expect, it } from 'vitest';
import { readSignature } from './signature';
import { matchByContent } from './signature-match';
import { streebog } from './streebog';

const hex = (bytes: Uint8Array | null): string => [...(bytes ?? [])].map((b) => b.toString(16).padStart(2, '0')).join('');
const data = new Uint8Array(1000).map((_, i) => (i * 31 + 7) & 0xff);
const fromBase64 = (value: string): Uint8Array => Uint8Array.from(atob(value), (char) => char.charCodeAt(0));

/** Открепленная подпись OpenSSL (RSA, SHA-256) тех же 1000 байт, сертификат с русским ФИО. */
const OPENSSL = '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';

/** Мини-кодировщик DER для подписи ГОСТ: такой же структуры, как у КриптоПро. */
function tlv(tag: number, ...parts: Uint8Array[]): Uint8Array {
  const body = new Uint8Array(parts.reduce((sum, part) => sum + part.length, 0));
  let offset = 0;
  for (const part of parts) {
    body.set(part, offset);
    offset += part.length;
  }
  const length = body.length < 128 ? [body.length] : body.length < 256 ? [0x81, body.length] : [0x82, body.length >> 8, body.length & 0xff];
  return new Uint8Array([tag, ...length, ...body]);
}
function oid(value: string): Uint8Array {
  const [a, b, ...rest] = value.split('.').map(Number);
  const bytes = [a * 40 + b];
  for (const part of rest) {
    const chunk = [part & 0x7f];
    for (let v = part >> 7; v > 0; v >>= 7) chunk.unshift((v & 0x7f) | 0x80);
    bytes.push(...chunk);
  }
  return tlv(0x06, new Uint8Array(bytes));
}
const utf8 = (value: string): Uint8Array => tlv(0x0c, new TextEncoder().encode(value));
const rdn = (type: string, value: string): Uint8Array => tlv(0x31, tlv(0x30, oid(type), utf8(value)));

function gostSignature(digest: Uint8Array): Uint8Array {
  const serial = tlv(0x02, new Uint8Array([0x01, 0x98, 0xc5, 0x83]));
  const issuer = tlv(0x30, rdn('2.5.4.3', 'Тестовый УЦ'));
  const subject = tlv(0x30, rdn('2.5.4.4', 'Сипаткин'), rdn('2.5.4.42', 'Владислав Алексеевич'), rdn('2.5.4.3', 'ООО «Проект»'), rdn('2.5.4.10', 'ООО «Проект»'));
  const algorithm = tlv(0x30, oid('1.2.643.7.1.1.1.1'));
  const validity = tlv(0x30, tlv(0x17, new TextEncoder().encode('240101000000Z')), tlv(0x17, new TextEncoder().encode('250101000000Z')));
  const tbs = tlv(0x30, tlv(0xa0, tlv(0x02, new Uint8Array([2]))), serial, algorithm, issuer, validity, subject, tlv(0x30, algorithm, tlv(0x03, new Uint8Array([0, 1]))));
  const certificate = tlv(0x30, tbs, tlv(0x30, oid('1.2.643.7.1.1.3.2')), tlv(0x03, new Uint8Array([0, 1])));
  const attributes = tlv(
    0xa0,
    tlv(0x30, oid('1.2.840.113549.1.9.3'), tlv(0x31, oid('1.2.840.113549.1.7.1'))),
    tlv(0x30, oid('1.2.840.113549.1.9.5'), tlv(0x31, tlv(0x17, new TextEncoder().encode('241028093000Z')))),
    tlv(0x30, oid('1.2.840.113549.1.9.4'), tlv(0x31, tlv(0x04, digest))),
  );
  const signer = tlv(0x30, tlv(0x02, new Uint8Array([1])), tlv(0x30, issuer, serial), tlv(0x30, oid('1.2.643.7.1.1.2.2')), attributes, tlv(0x30, oid('1.2.643.7.1.1.1.1')), tlv(0x04, new Uint8Array(64)));
  const signed = tlv(0x30, tlv(0x02, new Uint8Array([1])), tlv(0x31, tlv(0x30, oid('1.2.643.7.1.1.2.2'))), tlv(0x30, oid('1.2.840.113549.1.7.1')), tlv(0xa0, certificate), tlv(0x31, signer));
  return tlv(0x30, oid('1.2.840.113549.1.7.2'), tlv(0xa0, signed));
}

describe('readSignature', () => {
  it('подпись OpenSSL: подписант, время и хэш SHA-256 файла', () => {
    const info = readSignature(fromBase64(OPENSSL))!;
    expect(info.attached).toBe(false);
    expect(info.signers).toHaveLength(1);
    expect(info.signers[0].name).toBe('Тестов Тест Тестович');
    expect(info.signers[0].organization).toBe('ООО Тест');
    expect(info.signers[0].algorithm).toBe('sha256');
    expect(hex(info.signers[0].digest)).toBe('5097e7d587352f5097062ae679f37bda5802d9f875aba14c8cb4d1a188ada179');
    expect(info.signers[0].signedAt).toBeInstanceOf(Date);
  });

  it('подпись в Base64 с заголовком читается так же', () => {
    const pem = '-----BEGIN CMS-----\r\n' + OPENSSL.replace(/(.{64})/g, '$1\r\n') + '\r\n-----END CMS-----\r\n';
    expect(readSignature(new TextEncoder().encode(pem))?.signers[0].name).toBe('Тестов Тест Тестович');
  });

  it('подпись ГОСТ Р 34.10-2012: хэш Стрибог-256, ФИО из фамилии и имени сертификата', () => {
    const info = readSignature(gostSignature(streebog(data, 256)))!;
    expect(info.signers[0]).toMatchObject({ name: 'Сипаткин Владислав Алексеевич', organization: 'ООО «Проект»', algorithm: 'streebog256' });
    expect(info.signers[0].signedAt?.toISOString()).toBe('2024-10-28T09:30:00.000Z');
    expect(hex(info.signers[0].digest)).toBe(hex(streebog(data, 256)));
  });

  it('не подпись - null', () => {
    expect(readSignature(new TextEncoder().encode('просто текст'))).toBeNull();
    expect(readSignature(data)).toBeNull();
    expect(readSignature(new Uint8Array([0x30, 0x82, 0xff]))).toBeNull();
  });
});

describe('matchByContent', () => {
  it('находит файл по хэшу из подписи, не глядя на имена', async () => {
    const other = new Uint8Array(500).fill(7);
    const result = await matchByContent(
      [
        { path: 'Подписи/0198C583_Раздел 9.xls (1).sig', blob: new Blob([new Uint8Array(gostSignature(streebog(data, 256)))]) },
        { path: 'Подписи/openssl.p7s', blob: new Blob([new Uint8Array(fromBase64(OPENSSL))]) },
        { path: 'Подписи/чужая.sig', blob: new Blob([new Uint8Array(gostSignature(new Uint8Array(32)))]) },
        { path: 'Подписи/битая.sig', blob: new Blob(['не подпись']) },
      ],
      [
        { key: 'Другое.pdf', blob: new Blob([other]), signed: false },
        { key: 'Смета.xls', blob: new Blob([data]), signed: true },
      ],
      () => undefined,
      () => false,
    );
    expect(result.matches.get('Подписи/0198C583_Раздел 9.xls (1).sig')).toBe('Смета.xls');
    expect(result.matches.has('Подписи/чужая.sig')).toBe(false);
    expect(result.info.get('Подписи/битая.sig')).toBeNull();
    expect(result.info.get('Подписи/чужая.sig')?.signers[0].name).toBe('Сипаткин Владислав Алексеевич');
    // SHA-256 считает браузер (crypto.subtle); где его нет, подпись OpenSSL просто не сопоставляется.
    if (globalThis.crypto?.subtle) expect(result.matches.get('Подписи/openssl.p7s')).toBe('Смета.xls');
  });
});
