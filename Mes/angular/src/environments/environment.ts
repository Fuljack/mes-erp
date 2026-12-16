import { Environment } from '@abp/ng.core';

const baseUrl = 'http://localhost:4200';

export const environment = {
  production: false,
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
    requireHttps: true,
  },
  apis: {
    default: {
      // 经 dev server 代理（proxy.conf.json 将 /api 转发到 https://localhost:44334）
      url: baseUrl,
      rootNamespace: 'Mes',
    },
  },
} as Environment;
