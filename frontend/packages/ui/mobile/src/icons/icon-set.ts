/**
 * The icon set: the web curated set (`@notrelix/ui-icons`, lucide) plus the
 * glyphs phones need, rendered by lucide-react-native on react-native-svg.
 * Names are the lucide component names, 1:1 with web. Each icon is imported
 * from its own file so Metro bundles only these, not the whole library.
 */
import type { LucideIcon } from "lucide-react-native";
import AlertCircle from "lucide-react-native/icons/circle-exclamation-point";
import AlertTriangle from "lucide-react-native/icons/triangle-exclamation-point";
import Archive from "lucide-react-native/icons/archive";
import ArrowDown from "lucide-react-native/icons/arrow-down";
import ArrowLeft from "lucide-react-native/icons/arrow-left";
import ArrowRight from "lucide-react-native/icons/arrow-right";
import ArrowUp from "lucide-react-native/icons/arrow-up";
import AtSign from "lucide-react-native/icons/at-sign";
import Bell from "lucide-react-native/icons/bell";
import Bookmark from "lucide-react-native/icons/bookmark";
import Building2 from "lucide-react-native/icons/building-complex";
import Calendar from "lucide-react-native/icons/calendar";
import Check from "lucide-react-native/icons/check";
import CheckCircle2 from "lucide-react-native/icons/circle-check";
import ChevronDown from "lucide-react-native/icons/chevron-down";
import ChevronLeft from "lucide-react-native/icons/chevron-left";
import ChevronRight from "lucide-react-native/icons/chevron-right";
import ChevronUp from "lucide-react-native/icons/chevron-up";
import ChevronsUpDown from "lucide-react-native/icons/chevrons-up-down";
import Circle from "lucide-react-native/icons/circle";
import Clock from "lucide-react-native/icons/clock";
import Copy from "lucide-react-native/icons/copy";
import Crown from "lucide-react-native/icons/crown";
import Eye from "lucide-react-native/icons/eye";
import EyeOff from "lucide-react-native/icons/eye-off";
import FileQuestion from "lucide-react-native/icons/file-question-mark";
import FileText from "lucide-react-native/icons/file-text";
import Filter from "lucide-react-native/icons/funnel";
import Flag from "lucide-react-native/icons/flag";
import GripVertical from "lucide-react-native/icons/grip-vertical";
import Hash from "lucide-react-native/icons/hash";
import House from "lucide-react-native/icons/house";
import Inbox from "lucide-react-native/icons/inbox";
import Info from "lucide-react-native/icons/info";
import Key from "lucide-react-native/icons/key";
import Layers from "lucide-react-native/icons/layers";
import LayoutGrid from "lucide-react-native/icons/layout-grid";
import Link from "lucide-react-native/icons/link";
import Loader2 from "lucide-react-native/icons/loader-circle";
import Lock from "lucide-react-native/icons/lock";
import LockKeyhole from "lucide-react-native/icons/lock-keyhole";
import LogOut from "lucide-react-native/icons/log-out";
import Mail from "lucide-react-native/icons/mail";
import MessageSquare from "lucide-react-native/icons/message-square";
import Minus from "lucide-react-native/icons/minus";
import Monitor from "lucide-react-native/icons/monitor";
import Moon from "lucide-react-native/icons/moon";
import MoreHorizontal from "lucide-react-native/icons/ellipsis";
import PanelLeft from "lucide-react-native/icons/panel-left";
import Paperclip from "lucide-react-native/icons/paperclip";
import Pencil from "lucide-react-native/icons/pencil";
import Plus from "lucide-react-native/icons/plus";
import RefreshCw from "lucide-react-native/icons/refresh-cw";
import Reply from "lucide-react-native/icons/reply";
import Search from "lucide-react-native/icons/search";
import Send from "lucide-react-native/icons/send";
import Settings from "lucide-react-native/icons/settings";
import Share2 from "lucide-react-native/icons/share-2";
import Shield from "lucide-react-native/icons/shield";
import Smile from "lucide-react-native/icons/face-slightly-smiling";
import Sparkles from "lucide-react-native/icons/sparkles";
import Star from "lucide-react-native/icons/star";
import Sun from "lucide-react-native/icons/sun";
import Trash2 from "lucide-react-native/icons/trash";
import User from "lucide-react-native/icons/user";
import Users from "lucide-react-native/icons/users";
import WifiOff from "lucide-react-native/icons/wifi-off";
import X from "lucide-react-native/icons/x";
import Zap from "lucide-react-native/icons/zap";

export const ICONS = {
  AlertCircle,
  AlertTriangle,
  Archive,
  ArrowDown,
  ArrowLeft,
  ArrowRight,
  ArrowUp,
  AtSign,
  Bell,
  Bookmark,
  Building2,
  Calendar,
  Check,
  CheckCircle2,
  ChevronDown,
  ChevronLeft,
  ChevronRight,
  ChevronUp,
  ChevronsUpDown,
  Circle,
  Clock,
  Copy,
  Crown,
  Eye,
  EyeOff,
  FileQuestion,
  FileText,
  Filter,
  Flag,
  GripVertical,
  Hash,
  House,
  Inbox,
  Info,
  Key,
  Layers,
  LayoutGrid,
  Link,
  Loader2,
  Lock,
  LockKeyhole,
  LogOut,
  Mail,
  MessageSquare,
  Minus,
  Monitor,
  Moon,
  MoreHorizontal,
  PanelLeft,
  Paperclip,
  Pencil,
  Plus,
  RefreshCw,
  Reply,
  Search,
  Send,
  Settings,
  Share2,
  Shield,
  Smile,
  Sparkles,
  Star,
  Sun,
  Trash2,
  User,
  Users,
  WifiOff,
  X,
  Zap,
} as const satisfies Record<string, LucideIcon>;

export type IconName = keyof typeof ICONS;
export const ICON_NAMES = Object.keys(ICONS) as IconName[];
