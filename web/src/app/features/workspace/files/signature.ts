/**
 * Чтение открепленной подписи CMS (CAdES, PKCS#7): кто подписал, когда и хэш подписанного файла.
 * Имени файла в подписи нет, но по хэшу можно найти, к какому файлу она относится.
 */

export type DigestAlgorithm = 'streebog256' | 'streebog512' | 'sha1' | 'sha256' | 'sha384' | 'sha512';

export interface SignerInfo {
  /** ФИО или наименование владельца сертификата. */
  readonly name: string | null;
  /** Организация из сертификата. */
  readonly organization: string | null;
  readonly signedAt: Date | null;
  readonly algorithm: DigestAlgorithm | null;
  /** Хэш подписанных данных (атрибут messageDigest) - нет у подписей без подписанных атрибутов. */
  readonly digest: Uint8Array | null;
}

export interface SignatureInfo {
  readonly signers: readonly SignerInfo[];
  /** Подпись присоединённая - данные лежат внутри неё. */
  readonly attached: boolean;
}

const DIGESTS: Record<string, DigestAlgorithm> = {
  '1.2.643.7.1.1.2.2': 'streebog256',
  '1.2.643.7.1.1.2.3': 'streebog512',
  '1.3.14.3.2.26': 'sha1',
  '2.16.840.1.101.3.4.2.1': 'sha256',
  '2.16.840.1.101.3.4.2.2': 'sha384',
  '2.16.840.1.101.3.4.2.3': 'sha512',
};

const SIGNED_DATA = '1.2.840.113549.1.7.2';
const MESSAGE_DIGEST = '1.2.840.113549.1.9.4';
const SIGNING_TIME = '1.2.840.113549.1.9.5';
const COMMON_NAME = '2.5.4.3';
const SURNAME = '2.5.4.4';
const GIVEN_NAME = '2.5.4.42';
const ORGANIZATION = '2.5.4.10';

interface Node {
  readonly tag: number;
  /** Содержимое (без заголовка). */
  readonly start: number;
  readonly end: number;
  readonly children: readonly Node[] | null;
}

class Asn1Error extends Error {}

/** Разбор DER/BER: составные элементы - с потомками, неопределённая длина поддерживается. */
function parse(bytes: Uint8Array, offset: number, depth = 0): { node: Node; next: number } {
  if (depth > 40 || offset + 2 > bytes.length) throw new Asn1Error();
  const tag = bytes[offset];
  if ((tag & 0x1f) === 0x1f) throw new Asn1Error(); // многобайтовые теги в CMS не встречаются
  let position = offset + 1;
  const first = bytes[position++];
  const constructed = (tag & 0x20) !== 0;

  if (first === 0x80) {
    if (!constructed) throw new Asn1Error();
    const children: Node[] = [];
    while (true) {
      if (position + 2 > bytes.length) throw new Asn1Error();
      if (bytes[position] === 0 && bytes[position + 1] === 0) return { node: { tag, start: offset + 2, end: position, children }, next: position + 2 };
      const child = parse(bytes, position, depth + 1);
      children.push(child.node);
      position = child.next;
    }
  }

  let length = first;
  if (first & 0x80) {
    const count = first & 0x7f;
    if (count === 0 || count > 4 || position + count > bytes.length) throw new Asn1Error();
    length = 0;
    for (let i = 0; i < count; i++) length = length * 256 + bytes[position++];
  }
  const start = position;
  const end = start + length;
  if (end > bytes.length) throw new Asn1Error();
  if (!constructed) return { node: { tag, start, end, children: null }, next: end };

  const children: Node[] = [];
  while (position < end) {
    const child = parse(bytes, position, depth + 1);
    children.push(child.node);
    position = child.next;
  }
  return { node: { tag, start, end, children }, next: end };
}

function child(node: Node | undefined, index: number): Node | undefined {
  return node?.children?.[index];
}

function content(bytes: Uint8Array, node: Node): Uint8Array {
  // Составная OCTET STRING (BER) - склеиваем части.
  if (node.children) {
    const parts = node.children.map((part) => content(bytes, part));
    const result = new Uint8Array(parts.reduce((sum, part) => sum + part.length, 0));
    let offset = 0;
    for (const part of parts) {
      result.set(part, offset);
      offset += part.length;
    }
    return result;
  }
  return bytes.subarray(node.start, node.end);
}

function oid(bytes: Uint8Array, node: Node | undefined): string | null {
  if (!node || node.tag !== 0x06) return null;
  const data = bytes.subarray(node.start, node.end);
  if (data.length === 0) return null;
  const parts: number[] = [];
  let value = 0;
  for (const byte of data) {
    value = value * 128 + (byte & 0x7f);
    if (!(byte & 0x80)) {
      if (parts.length === 0) parts.push(value < 80 ? Math.floor(value / 40) : 2, value < 80 ? value % 40 : value - 80);
      else parts.push(value);
      value = 0;
    }
  }
  return parts.join('.');
}

function text(bytes: Uint8Array, node: Node): string {
  const data = bytes.subarray(node.start, node.end);
  if (node.tag === 0x1e) {
    // BMPString - UTF-16BE
    let result = '';
    for (let i = 0; i + 1 < data.length; i += 2) result += String.fromCharCode((data[i] << 8) | data[i + 1]);
    return result;
  }
  return new TextDecoder(node.tag === 0x0c ? 'utf-8' : 'latin1').decode(data);
}

function time(bytes: Uint8Array, node: Node | undefined): Date | null {
  if (!node || (node.tag !== 0x17 && node.tag !== 0x18)) return null;
  const value = text(bytes, node);
  const match = (node.tag === 0x17 ? /^(\d{2})(\d{2})(\d{2})(\d{2})(\d{2})(\d{2})?Z$/ : /^(\d{4})(\d{2})(\d{2})(\d{2})(\d{2})(\d{2})?(?:\.\d+)?Z$/).exec(value);
  if (!match) return null;
  let year = +match[1];
  if (node.tag === 0x17) year += year < 50 ? 2000 : 1900;
  return new Date(Date.UTC(year, +match[2] - 1, +match[3], +match[4], +match[5], +(match[6] ?? 0)));
}

/** Атрибуты имени: OID → первое значение. */
function names(bytes: Uint8Array, name: Node | undefined): Map<string, string> {
  const result = new Map<string, string>();
  for (const set of name?.children ?? []) {
    for (const pair of set.children ?? []) {
      const key = oid(bytes, child(pair, 0));
      const value = child(pair, 1);
      if (key && value && !value.children && !result.has(key)) result.set(key, text(bytes, value).trim());
    }
  }
  return result;
}

function same(a: Uint8Array, b: Uint8Array): boolean {
  return a.length === b.length && a.every((value, index) => value === b[index]);
}

/** Подпись бывает сохранена в Base64 (с заголовком «-----BEGIN ...-----» или без). */
function decode(raw: Uint8Array): Uint8Array {
  if (raw[0] === 0x30) return raw;
  const source = new TextDecoder('latin1').decode(raw).replace(/-----[^-]+-----/g, '').replace(/[\s\r\n]/g, '');
  if (!/^[A-Za-z0-9+/=_-]+$/.test(source)) throw new Asn1Error();
  const binary = atob(source.replace(/-/g, '+').replace(/_/g, '/'));
  const bytes = new Uint8Array(binary.length);
  for (let i = 0; i < binary.length; i++) bytes[i] = binary.charCodeAt(i);
  return bytes;
}

/** null - файл не похож на подпись CMS. */
export function readSignature(raw: Uint8Array): SignatureInfo | null {
  try {
    const bytes = decode(raw);
    const root = parse(bytes, 0).node;
    if (oid(bytes, child(root, 0)) !== SIGNED_DATA) return null;
    const signed = child(child(root, 1), 0);
    if (!signed?.children) return null;

    const encapsulated = signed.children[2];
    const attached = child(encapsulated, 1) !== undefined;

    const certificates = signed.children.filter((node) => node.tag === 0xa0).flatMap((node) => node.children ?? []);
    const signerSet = signed.children[signed.children.length - 1];
    const signers = (signerSet?.tag === 0x31 ? (signerSet.children ?? []) : []).map((info): SignerInfo => {
      const parts = info.children ?? [];
      const sid = parts[1];
      const algorithm = DIGESTS[oid(bytes, child(parts[2], 0)) ?? ''] ?? null;

      let digest: Uint8Array | null = null;
      let signedAt: Date | null = null;
      const attributes = parts.find((node) => node.tag === 0xa0);
      for (const attribute of attributes?.children ?? []) {
        const type = oid(bytes, child(attribute, 0));
        const value = child(child(attribute, 1), 0);
        if (!value) continue;
        if (type === MESSAGE_DIGEST && value.tag === 0x04) digest = content(bytes, value).slice();
        if (type === SIGNING_TIME) signedAt = time(bytes, value);
      }

      // Сертификат подписанта: по издателю и серийному номеру (или берём единственный).
      const serial = sid?.tag === 0x30 ? child(sid, 1) : undefined;
      const certificate =
        certificates.find((certificate) => {
          const tbs = child(certificate, 0);
          const offset = child(tbs, 0)?.tag === 0xa0 ? 1 : 0;
          const number = child(tbs, offset);
          return serial !== undefined && number !== undefined && same(content(bytes, number), content(bytes, serial));
        }) ?? (certificates.length === 1 ? certificates[0] : undefined);

      let name: string | null = null;
      let organization: string | null = null;
      if (certificate) {
        const tbs = child(certificate, 0);
        const offset = child(tbs, 0)?.tag === 0xa0 ? 1 : 0;
        const subject = names(bytes, child(tbs, offset + 4));
        const person = [subject.get(SURNAME), subject.get(GIVEN_NAME)].filter(Boolean).join(' ');
        name = person || subject.get(COMMON_NAME) || null;
        organization = subject.get(ORGANIZATION) ?? null;
        if (organization === name) organization = null;
      }

      return { name, organization, signedAt, algorithm, digest };
    });

    return { signers, attached };
  } catch {
    return null;
  }
}
