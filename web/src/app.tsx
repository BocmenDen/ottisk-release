import { IconSprite } from './ui/Icons';
import { route } from './lib/router';
import { isMock } from './api/mock';
import { Home } from './screens/Home';
import { MapScreen } from './screens/MapScreen';
import { Profile } from './screens/Profile';
import { NotFound } from './screens/NotFound';
import { ScanScreen } from './screens/ScanScreen';
import { Lab } from './screens/Lab';
import { StoryScreen } from './screens/StoryScreen';
import { RouteBuiltScreen } from './screens/RouteBuiltScreen';
import { RoutePlanScreen } from './screens/RoutePlanScreen';
import { SearchScreen } from './screens/SearchScreen';
import { HistoryScreen, SavedScreen } from './screens/LibraryScreens';
import { WalkScreen } from './screens/WalkScreen';
import { Toasts } from './ui/Toast';
import { PhotoViewer } from './story/Viewer';
import { t } from './i18n';

function Screen() {
  switch (route.value.parts[0] ?? '') {
    case '': return <Home />;
    case 'map': return <MapScreen />;
    case 'profile': return <Profile />;
    case 'place': return <StoryScreen />;
    case 'history': return <HistoryScreen />;
    case 'search': return <SearchScreen />;
    case 'walk': return <WalkScreen />;
    case 'saved': return <SavedScreen />;
    case 'scan': return <ScanScreen />;
    case 'route': return route.value.parts[1] === 'built' ? <RouteBuiltScreen /> : <RoutePlanScreen />;

    case 'lab': return import.meta.env.DEV || import.meta.env.VITE_MOCK === '1' ? <Lab /> : <NotFound />;
    default: return <NotFound />;
  }
}

export function App() {
  return (
    <div class="shell">
      <IconSprite />
      {isMock() && <div class="mockbadge">{t('app.mock')}</div>}
      <Screen key={route.value.parts[0] ?? ''} />
      <Toasts />
      <PhotoViewer />
    </div>
  );
}
