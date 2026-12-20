const { resolve } = require('node:path');

// Playwright loads the test helper as CommonJS, where import.meta cannot be parsed.
module.exports = resolve(__dirname, '../../..');
