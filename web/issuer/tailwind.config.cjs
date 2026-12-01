/** @type {import('tailwindcss').Config} */
module.exports = {
  presets: [require("@babimeh/shared-ui/tailwind.preset.js")],
  content: ["./index.html", "./src/**/*.{ts,tsx}", "../shared-ui/react/**/*.{ts,tsx}"],
  theme: {
    extend: {},
  },
  plugins: [],
};
