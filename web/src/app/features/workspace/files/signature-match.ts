import { DigestAlgorithm, SignatureInfo, readSignature } from './signature';
import { Streebog } from './streebog';

/** Хэш SHA считается браузером целиком в памяти - для больших файлов не считаем. */
const MAX_SHA_SIZE = 256 * 1024 * 1024;
const CHUNK = 4 * 1024 * 1024;

export interface MatchSignature {
  readonly path: string;
  readonly blob: Blob;
}

export interface MatchFile {
  readonly key: string;
  readonly blob: Blob;
  /** Сначала проверяются файлы без подписей: подпись без пары скорее всего от них. */
  readonly signed: boolean;
}

export interface MatchProgress {
  readonly done: number;
  readonly total: number;
}

export interface MatchResult {
  /** Подпись → её сведения (null - не удалось прочитать). */
  readonly info: ReadonlyMap<string, SignatureInfo | null>;
  /** Подпись → ключ файла, хэш которого совпал с хэшем в подписи. */
  readonly matches: ReadonlyMap<string, string>;
}

/** Хэши файла по нужным алгоритмам за одно чтение. */
export async function fileDigests(blob: Blob, algorithms: ReadonlySet<DigestAlgorithm>, cancelled: () => boolean): Promise<Map<DigestAlgorithm, Uint8Array>> {
  const result = new Map<DigestAlgorithm, Uint8Array>();
  const streebogs = [...algorithms].filter((algorithm) => algorithm === 'streebog256' || algorithm === 'streebog512').map((algorithm) => [algorithm, new Streebog(algorithm === 'streebog256' ? 256 : 512)] as const);
  if (streebogs.length > 0) {
    // Частями по 4 МБ: большой файл не загружается в память целиком.
    for (let offset = 0; offset < blob.size; offset += CHUNK) {
      if (cancelled()) return result;
      const value = new Uint8Array(await blob.slice(offset, offset + CHUNK).arrayBuffer());
      for (const [, hash] of streebogs) hash.update(value);
    }
    for (const [algorithm, hash] of streebogs) result.set(algorithm, hash.digest());
  }

  const subtle = globalThis.crypto?.subtle;
  const sha = [...algorithms].filter((algorithm) => algorithm.startsWith('sha'));
  if (sha.length > 0 && subtle && blob.size <= MAX_SHA_SIZE && !cancelled()) {
    const data = await blob.arrayBuffer();
    const names: Record<string, string> = { sha1: 'SHA-1', sha256: 'SHA-256', sha384: 'SHA-384', sha512: 'SHA-512' };
    for (const algorithm of sha) result.set(algorithm, new Uint8Array(await subtle.digest(names[algorithm], data)));
  }
  return result;
}

function equal(a: Uint8Array, b: Uint8Array): boolean {
  if (a.length !== b.length) return false;
  let forward = true;
  let backward = true;
  for (let i = 0; i < a.length && (forward || backward); i++) {
    if (a[i] !== b[i]) forward = false;
    if (a[i] !== b[b.length - 1 - i]) backward = false;
  }
  return forward || backward;
}

/**
 * Поиск файлов для подписей по содержимому: в подписи записан хэш подписанного файла,
 * файлы папки хэшируются по очереди, пока для всех подписей не найдётся пара.
 */
export async function matchByContent(
  signatures: readonly MatchSignature[],
  files: readonly MatchFile[],
  progress: (value: MatchProgress) => void,
  cancelled: () => boolean,
): Promise<MatchResult> {
  const info = new Map<string, SignatureInfo | null>();
  const matches = new Map<string, string>();
  const wanted = new Map<string, { algorithm: DigestAlgorithm; digest: Uint8Array }[]>();

  for (const signature of signatures) {
    const parsed = readSignature(new Uint8Array(await signature.blob.arrayBuffer()));
    info.set(signature.path, parsed);
    const digests = (parsed?.signers ?? []).flatMap((signer) => (signer.algorithm && signer.digest ? [{ algorithm: signer.algorithm, digest: signer.digest }] : []));
    if (digests.length > 0) wanted.set(signature.path, digests);
  }

  const queue = [...files].sort((a, b) => Number(a.signed) - Number(b.signed));
  const total = queue.reduce((sum, file) => sum + file.blob.size, 0);
  let done = 0;
  progress({ done, total });

  for (const file of queue) {
    if (wanted.size === 0 || cancelled()) break;
    const algorithms = new Set([...wanted.values()].flat().map((entry) => entry.algorithm));
    const digests = await fileDigests(file.blob, algorithms, cancelled);
    for (const [path, entries] of wanted) {
      if (entries.some((entry) => digests.has(entry.algorithm) && equal(digests.get(entry.algorithm)!, entry.digest))) {
        matches.set(path, file.key);
        wanted.delete(path);
      }
    }
    done += file.blob.size;
    progress({ done, total });
  }

  return { info, matches };
}
