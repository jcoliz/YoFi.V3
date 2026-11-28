// https://nuxt.com/docs/api/configuration/nuxt-config
// https://nuxt.com/docs/4.x/getting-started/layers
export default defineNuxtConfig({
  appConfig: {
    name: 'YoFi.V3.Base',
    icon: 'pie-chart',
    description: 'Your own data, your own finances (Base Layer)',
    siteUrl: '',
    supportEmail: 'support@localhost',
    debugLogging: {
      minimumLevel: 'debug',
      sinks: {
        console: true,
        localStorage: true,
        applicationInsights: true,
      },
    },
  },
})
