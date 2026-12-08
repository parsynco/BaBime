const preset = require("./shared-ui/tailwind.preset.js");

/** @type {import('tailwindcss').Config} */
module.exports = {
  presets: [preset],
  darkMode: "class",
  content: ["../src/InsuHub.SuperAdmin/**/*.cshtml"],
  theme: { extend: {} },
  plugins: [],
};
