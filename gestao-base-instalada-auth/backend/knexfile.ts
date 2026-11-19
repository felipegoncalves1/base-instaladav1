import type { Knex } from 'knex';
import dotenv from 'dotenv';
import path from 'path';

// Load .env parameters
dotenv.config({ path: path.join(__dirname, '.env') });

const config: { [key: string]: Knex.Config } = {
  development: {
    client: 'mysql2',
    connection: {
      host: process.env.DB_HOST || 'localhost',
      port: parseInt(process.env.DB_PORT || '3306', 10),
      user: process.env.DB_USER || 'root',
      password: process.env.DB_PASSWORD || '',
      database: process.env.DB_NAME || 'base_instalada_auth',
      charset: 'utf8mb4',
      timezone: '-03:00'
    },
    pool: {
      min: 2,
      max: 10,
      afterCreate: (conn: any, done: (err: Error | null, conn: any) => void) => {
        conn.query("SET time_zone = '-03:00'", (err: Error | null) => done(err, conn));
      }
    },
    migrations: {
      tableName: 'knex_migrations',
      directory: path.join(__dirname, 'src/database/migrations')
    },
    seeds: {
      directory: path.join(__dirname, 'src/database/seeds')
    }
  }
};

export default config;
module.exports = config;
