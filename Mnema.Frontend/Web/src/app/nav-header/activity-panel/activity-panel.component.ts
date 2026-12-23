import {ChangeDetectionStrategy, Component, computed, effect, inject} from '@angular/core';
import {TranslocoDirective} from "@jsverse/transloco";
import {DateTime} from "luxon";
import {Activity, ActivityCategory, ActivityStatus} from "@mnema/_models/common/activity";
import {ActivityService} from "../../_services/activity.service";
import {SignalRService} from "../../_services/signal-r.service";
import {TimePipe} from "../../_pipes/time.pipe";

const MAX_FINISHED_PER_CATEGORY = 5;

const CATEGORIES = [
  {category: ActivityCategory.Metadata, key: 'metadata', icon: 'fa fa-tags'},
  {category: ActivityCategory.Releases, key: 'releases', icon: 'fa fa-rss'},
  {category: ActivityCategory.Search, key: 'search', icon: 'fa fa-magnifying-glass'},
  {category: ActivityCategory.Database, key: 'database', icon: 'fa fa-database'},
];

interface Segment {
  weight: number;
  progress: number | null;
}

@Component({
  selector: 'app-activity-panel',
  templateUrl: './activity-panel.component.html',
  styleUrl: './activity-panel.component.scss',
  imports: [TranslocoDirective, TimePipe],
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class ActivityPanelComponent {

  private readonly activityService = inject(ActivityService);
  private readonly signalR = inject(SignalRService);

  protected readonly disconnected = this.signalR.disconnected;
  protected readonly reconnecting = this.signalR.reconnecting;

  protected readonly ActivityStatus = ActivityStatus;
  protected readonly runningCount = computed(() => this.activityService.running().length);

  protected readonly groups = computed(() => {
    const running = this.activityService.running();

    return CATEGORIES
      .map(c => ({
        ...c,
        items: running.filter(a => a.category === c.category).map(activity => ({
          activity,
          segments: this.segments(activity),
          percentage: this.percentage(activity),
        }))
      }))
      .filter(group => group.items.length > 0);
  });

  protected readonly finished = computed(() => this.mostRecentPerCategory(this.activityService.finished())
    .map(activity => ({
      activity,
      // At least 1, the pipe shows 0 as unknown
      seconds: Math.max(1, Math.round((Date.parse(activity.finishedUtc!) - Date.parse(activity.startedUtc)) / 1000)),
      when: DateTime.fromISO(activity.finishedUtc!).toRelative({style: 'short'}),
    })));

  constructor() {
    effect(() => this.activityService.markSeen());
  }

  protected reconnect() {
    void this.signalR.reconnect();
  }

  protected dismissActivity(activity: Activity) {
    this.activityService.dismissActivity(activity.id).subscribe();
  }

  /** Frequent activities, like checking for releases, would otherwise push out all others */
  private mostRecentPerCategory(finished: Activity[]): Activity[] {
    const counts = new Map<ActivityCategory, number>();

    return finished.filter(({category}) => {
      const count = (counts.get(category) ?? 0) + 1;
      counts.set(category, count);
      return count <= MAX_FINISHED_PER_CATEGORY;
    });
  }

  private segments(activity: Activity): Segment[] {
    return activity.stageWeights.map((weight, index) => {
      const stage = index + 1;
      if (stage < activity.stage) return {weight, progress: 1};
      if (stage > activity.stage) return {weight, progress: 0};

      return {weight, progress: activity.stageProgress ?? null};
    });
  }

  private percentage(activity: Activity): number | null {
    if (activity.stage === 1 && activity.stageProgress == null) return null;

    const completed = activity.stageWeights.slice(0, activity.stage - 1).reduce((sum, w) => sum + w, 0);
    const current = activity.stageWeights[activity.stage - 1] * (activity.stageProgress ?? 0);

    return Math.floor((completed + current) * 100 + 0.001);
  }
}
