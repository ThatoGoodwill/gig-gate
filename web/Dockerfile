FROM node:24-alpine AS dependencies
WORKDIR /app/web
COPY web/package.json web/package-lock.json ./
RUN npm ci

FROM node:24-alpine AS build
WORKDIR /app
COPY --from=dependencies /app/web/node_modules ./web/node_modules
COPY web/ ./web/
COPY openapi/ ./openapi/
WORKDIR /app/web
ENV NEXT_TELEMETRY_DISABLED=1
RUN npm run generate:api
RUN npm run build
RUN mkdir -p public

FROM node:24-alpine AS runner
WORKDIR /app/web
ENV NODE_ENV=production
ENV NEXT_TELEMETRY_DISABLED=1
COPY --from=dependencies /app/web/node_modules ./node_modules
COPY --from=build /app/web/.next ./.next
COPY --from=build /app/web/package.json ./package.json
COPY --from=build /app/web/next.config.ts ./next.config.ts
COPY --from=build /app/web/public ./public
EXPOSE 3000
CMD ["npm", "start"]
