import knex from 'knex';
import { env } from './env';

const db = knex({
  client: 'mysql2',
  connection: {
    host: env.db.host,
    port: env.db.port,
    user: env.db.user,
    password: env.db.password,
    database: env.db.database,
    charset: 'utf8mb4',
    timezone: '-03:00'
  },
  pool: {
    min: 2,
    max: 10,
    afterCreate: (conn: any, done: (err: Error | null, conn: any) => void) => {
      conn.query("SET time_zone = '-03:00'", (err: Error | null) => done(err, conn));
    }
  }
});

export default db;
