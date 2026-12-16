import { Environment } from '@abp/ng.core';

const baseUrl = 'http://localhost:4200';

export const environment = {
  production: true,
  application: {
    baseUrl,
    name: 'Mes',
    logoUrl: '',
  },
  oAuthConfig: {
    issuer: 'https://localhost:44334/',
    redirectUri: baseUrl,
    clientId: 'Mes_App',
    responseType: 'code',
    scope: 'offline_access Mes',
    requireHttps: true
  },
  apis: {
    default: {
      // 同源部署：由站点自身的 /api 反向代理转发到后端 https://localhost:44334
      url: baseUrl,
      rootNamespace: 'Mes',
    },
  },
} as Environment;
