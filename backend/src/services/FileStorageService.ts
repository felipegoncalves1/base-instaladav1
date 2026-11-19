import fs from 'fs';
import path from 'path';
import crypto from 'crypto';

// ─── Config ───────────────────────────────────────────────────────────────────

const UPLOAD_DIR = process.env.UPLOAD_DIR || './uploads';

// ─── Interfaces ───────────────────────────────────────────────────────────────

export interface StoredFile {
  storagePath: string;  // path relative to UPLOAD_DIR
  fileName: string;     // uuid-based safe name
  sizeBytes: number;
  checksum: string;     // SHA-256 hex
}

// ─── Service ──────────────────────────────────────────────────────────────────

export class FileStorageService {

  static getBaseDir(): string {
    const abs = path.isAbsolute(UPLOAD_DIR) ? UPLOAD_DIR : path.resolve(process.cwd(), UPLOAD_DIR);
    return abs;
  }

  static getAbsolutePath(storagePath: string): string {
    return path.join(this.getBaseDir(), storagePath);
  }

  static ensureDir(subDir: string): string {
    const dir = path.join(this.getBaseDir(), subDir);
    if (!fs.existsSync(dir)) fs.mkdirSync(dir, { recursive: true });
    return dir;
  }

  // Save a file buffer to disk under <UPLOAD_DIR>/<subDir>/<fileName>
  // storagePath returned is "<subDir>/<fileName>" (relative, safe to store in DB)
  static async save(subDir: string, fileName: string, buffer: Buffer): Promise<StoredFile> {
    const dir = this.ensureDir(subDir);
    const absPath = path.join(dir, fileName);
    fs.writeFileSync(absPath, buffer);

    const stat = fs.statSync(absPath);
    const checksum = crypto.createHash('sha256').update(buffer).digest('hex');

    return {
      storagePath: path.posix.join(subDir, fileName),
      fileName,
      sizeBytes: stat.size,
      checksum,
    };
  }

  // Read a file from disk — throws 404-tagged error if not found
  static readStream(storagePath: string): fs.ReadStream {
    const abs = this.getAbsolutePath(storagePath);
    if (!fs.existsSync(abs)) {
      throw Object.assign(new Error('Arquivo não encontrado no storage.'), { status: 404 });
    }
    return fs.createReadStream(abs);
  }

  // Delete a file from disk (silently succeeds if already gone)
  static async delete(storagePath: string): Promise<void> {
    const abs = this.getAbsolutePath(storagePath);
    try {
      if (fs.existsSync(abs)) fs.unlinkSync(abs);
    } catch {
      // Non-fatal: DB soft-delete already hides the record
    }
  }
}
