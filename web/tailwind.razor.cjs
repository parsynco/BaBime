const preset = require("./shared-ui/tailwind.preset.js");

/** @type {import('tailwindcss').Config} */
module.exports = {
  presets: [preset],
  content: [
    "../src/InsuHub.Web/**/*.cshtml",
    "../src/InsuHub.Admin/**/*.cshtml",
    "../src/InsuHub.SuperAdmin/**/*.cshtml",
    "../src/InsuHub.TenantPanel/**/*.cshtml",
    "../src/InsuHub.Issuer/**/*.cshtml",
    "../src/InsuHub.Customer/**/*.cshtml",
  ],
  theme: {
    extend: {},
  },
  plugins: [],
};
