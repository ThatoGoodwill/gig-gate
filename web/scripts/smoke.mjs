import assert from "node:assert/strict";
import { spawn } from "node:child_process";
import { setTimeout as delay } from "node:timers/promises";
import { chromium } from "playwright";

const baseUrl = "http://127.0.0.1:3000";
const server = spawn(process.execPath, ["node_modules/next/dist/bin/next", "start", "--hostname", "127.0.0.1"], {
  env: { ...process.env, PORT: "3000", NEXT_TELEMETRY_DISABLED: "1" },
  stdio: "ignore",
});

let browser;
try {
  let ready = false;
  for (let attempt = 0; attempt < 60; attempt += 1) {
    try {
      const response = await fetch(baseUrl);
      if (response.ok) { ready = true; break; }
    } catch {}
    await delay(500);
  }
  assert.equal(ready, true, "Next.js production server did not become ready");

  browser = await chromium.launch({ headless: true });
  const page = await browser.newPage();

  await page.goto(baseUrl);
  await page.getByRole("heading", { name: /Find your people/ }).waitFor();
  await page.getByRole("heading", { name: "The scene is warming up." }).waitFor();

  await page.goto(`${baseUrl}/login`);
  await page.getByRole("heading", { name: "Welcome back" }).waitFor();
  await page.getByLabel("Email address").waitFor();
  await page.getByLabel("Password").waitFor();

  await page.goto(`${baseUrl}/register`);
  await page.getByRole("heading", { name: "Create your account" }).waitFor();
  await page.getByLabel("Your name").waitFor();

  await page.goto(`${baseUrl}/organiser`);
  await page.getByRole("heading", { name: "Welcome back" }).waitFor();
  assert.match(page.url(), /login/);

  await page.goto(`${baseUrl}/tickets`);
  await page.getByRole("heading", { name: "Welcome back" }).waitFor();
  assert.match(page.url(), /login/);

  console.log("Playwright smoke tests passed: discovery, auth forms and protected routes.");
} finally {
  if (browser) await browser.close();
  server.kill("SIGTERM");
}
