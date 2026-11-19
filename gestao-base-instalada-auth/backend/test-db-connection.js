const mysql = require('mysql2');
require('dotenv').config();

const connection = mysql.createConnection({
  host: process.env.DB_HOST || 'localhost',
  port: parseInt(process.env.DB_PORT || '3306', 10),
  user: process.env.DB_USER || 'root',
  password: process.env.DB_PASSWORD || '',
  database: process.env.DB_NAME || 'base_instalada_auth'
});

connection.connect((err) => {
  if (err) {
    console.error('Erro:', err.message);
    process.exit(1);
  }
  
  // Select all users in current database
  connection.query('SELECT id, name, email, login, status, auth_type FROM users;', (err, results) => {
    if (err) {
      console.error(err);
      connection.end();
      process.exit(1);
    }
    console.log('Usuários cadastrados no banco:', results);
    connection.end();
    process.exit(0);
  });
});
