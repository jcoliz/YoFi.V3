// https://nuxt.com/docs/api/configuration/nuxt-config
// https://nuxt.com/docs/4.x/getting-started/layers
// @ts-ignore - Template file copied to deployment target; defineNuxtConfig resolved there
export default defineNuxtConfig({
  appConfig: {
    name: 'ListsWebApp.Brand',
    logo: '/brand-24.png',
    logoLarge: '/brand-96.png',
    description: 'Brand template layer for ListsWebApp Nuxt 3 application (Brand Layer)',
    siteUrl: '',
    supportEmail: 'support@localhost',
    ogImage: '/brand-96.png',
    // Production appConfig overrides are expected to set minimumLevel to "info" and explicitly
    // configure each public sink for that deployment.
    debugLogging: {
      minimumLevel: 'debug',
      sinks: {
        console: false, // Just so you can see this is working
        localStorage: true,
        applicationInsights: true,
      },
    },
  },
})
