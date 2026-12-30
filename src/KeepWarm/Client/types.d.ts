export interface EventRow {
    id:string; jobId:string; name:string; portal:string; description:string; method:string; url:string;
    revision:number; trigger:string; timeoutSeconds:number; outcome:string;
    code:number|null; durationMs:number|null; retries:number; start:string; finish:string; due:string;
    time:string; error:string; recovery:boolean; removed:boolean;
}
export interface Job {
    id:string; name:string; portal:string; description:string; method:string; url:string; revision:number;
    intervalSeconds:number; timeoutSeconds:number; enabled:boolean; latest:EventRow;
    active:EventRow; success:string; failure:string; streak:number; next:string;
    expectedCode?:number; slowMs?:number; retries?:number; contains?:string; jsonPath?:string; jsonValue?:string;
    marks:EventRow[]; healthSince:number; body?:string; contentType?:string;
}
export interface Bucket { start:string; end:string; success:number; failed:number; skipped:number }
export interface Certificate {
    observed:string; expires:string; days:number; expired:boolean; critical:boolean; warning:boolean;
}
export interface Risk {
    active:boolean; https:boolean; certificate:Certificate|null; latestMs:number|null; baselineMs:number|null;
    slowCount:number; degraded:boolean; possibleColdStart:boolean;
}
export interface WarmingJob {
    risk:Risk|null;
    id:string; name:string; portal:string; state:string; reason:string|null; attention:boolean;
    attemptOutcome:string|null; attemptReason:string|null;
    next:string|null; runId:string|null; due:string|null; lastAttempt:string|null; lastSuccess:string|null; missed:number;
}
export interface Warming {
    now:string; from:string; to:string; partial:boolean; jobs:WarmingJob[]; portals:{name:string;attention:number}[];
    slots:{eligible:number;attempted:number;succeeded:number;missed:number;successRate:number|null;executionRate:number|null}|null;
}
export interface Monitoring {
    from:string; to:string; percentage:number;
    gaps:{from:string;to:string;estimated:boolean;cause:"restart"|"unclean"|"heartbeat"|"pending"|"unknown";
        affected:{jobId:string;name:string;portal:string;first:string;count:number}[]|null}[];
}
export interface State {
    emptyCalendars:string[];
    warming:Warming;
    instance:string; started:string; now:string; heartbeat:string; from:string; to:string;
    scheduler:{responsive:boolean;active:number;overdue:number;stalled:number;missed:number;peakDelayMs:number};
    completeness:{limited:boolean;pending:number;missing:boolean;delayed:boolean;monitoring:Monitoring|null};
    partial:boolean; coverage:string; oldest:string; jobs:Job[]; chart:Bucket[];
    filters:{id:string,name:string,removed:boolean}[];
    historyPortals:string[];
    portals:{name:string;jobs:number;enabled:number;failing:number;maintenance?:{active:boolean;starts:string;ends:string}}[];
    history:{days:number;cutoff:string;lastCleanup:string;pending:number;lagSeconds:number;dropped:number;recovering:boolean;deleted:number;writeFailed:boolean;cleanupFailed:boolean};
    totals:{manual:number;scheduled:number;success?:number;failed?:number;running?:number;cancelled?:number;skipped?:number;
        rate?:number;average?:number;p95?:number}|null;
}
export type Request = (path:string,method?:string,data?:unknown,headers?:Record<string,string>)=>Promise<any>;
export type Command = (path:string,method:string,revision?:number,data?:unknown)=>Promise<any>;
