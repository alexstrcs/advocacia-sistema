// Service worker do app instalado (PWA).
// Telas: busca sempre no servidor primeiro (o sistema muda e todos veem a versão nova na hora);
// a cópia guardada só é usada quando o celular está sem internet.
// Dados (/api/...) nunca são guardados no aparelho: informação de cliente fica só no servidor.
"use strict";

const CACHE = "pcp-telas-v7";
const TELAS = [
  "/", "/index.html", "/styles.css?v=14", "/app.js?v=14", "/componentes.js?v=14", "/telas-escritorio.js?v=14", "/telas-ia.js?v=14",
  "/telas-acesso.js?v=14", "/telas-cobranca.js?v=14", "/img/logo.svg", "/manifest.json",
];

self.addEventListener("install", (e) => {
  e.waitUntil(caches.open(CACHE).then((c) => c.addAll(TELAS)).then(() => self.skipWaiting()));
});

self.addEventListener("activate", (e) => {
  e.waitUntil(caches.keys()
    .then((nomes) => Promise.all(nomes.filter((n) => n !== CACHE).map((n) => caches.delete(n))))
    .then(() => self.clients.claim()));
});

self.addEventListener("fetch", (e) => {
  const url = new URL(e.request.url);
  if (e.request.method !== "GET" || url.origin !== location.origin || url.pathname.startsWith("/api/")) return;

  e.respondWith(fetch(e.request)
    .then((r) => {
      if (r.ok && r.type === "basic") {
        const copia = r.clone();
        caches.open(CACHE).then((c) => c.put(e.request, copia));
      }
      return r;
    })
    .catch(async () => (await caches.match(e.request)) ?? (e.request.mode === "navigate" ? caches.match("/index.html") : Response.error())));
});
