import { norrsken as core } from '@norrsken/core/vite'

/** Builds the app's React pages. Add it after the React plugin. */
export const norrsken = () => core('@norrsken/react', ['react', 'react-dom'], ['react-dom/client'])
