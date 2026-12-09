# syntax=docker/dockerfile:1
FROM node:26.14.0-alpine AS build
WORKDIR /web
COPY Front/package.json Front/package-lock.json ./
RUN npm ci
COPY Front/ ./
RUN npm run build

FROM nginx:1.30.8-alpine AS runtime
COPY Front/nginx.conf /etc/nginx/conf.d/default.conf
COPY --from=build /web/dist/nexo-web/browser /usr/share/nginx/html
