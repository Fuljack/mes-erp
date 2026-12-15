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
    issuer: 'https://localhost:44365/',
    redirectUri: baseUrl,
    clientId: 'Mes_App',
    responseType: 'code',
    scope: 'offline_access Mes',
    requireHttps: true,
  },
  apis: {
    default: {
      url: 'https://localhost:44365',
      rootNamespace: 'Mes',
    },
  },
} as Environment;
